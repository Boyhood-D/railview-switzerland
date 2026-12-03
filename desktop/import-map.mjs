import { DatabaseSync } from 'node:sqlite';
import { readFileSync, writeFileSync } from 'node:fs';
import { gunzipSync, gzipSync } from 'node:zlib';
import { convert, placeRows } from './map-places.mjs';

const [railPath, namesPath, borderPath, output] = process.argv.slice(2);
if (railPath === '--places-only') {
  if (!namesPath || !borderPath) throw new Error('Usage: node import-map.mjs --places-only names.csv map.gz');
  const geometry = gunzipSync(readFileSync(borderPath)).toString('utf8').split('\n')
    .filter(row => row.startsWith('B\t') || row.startsWith('R\t'));
  const places = placeRows(namesPath);
  writeFileSync(borderPath, gzipSync([...geometry, ...places].join('\n')));
  console.log(places.length + ' populated places');
  process.exit(0);
}
if (!output) throw new Error('Usage: node import-map.mjs railway.gpkg names.csv boundaries.gpkg map.gz');
const database = new DatabaseSync(railPath, { readOnly: true });
const segments = [];
function extract(record, outputPolylines) {
  const buffer = Buffer.from(record.geom);
  const envelope = [0, 32, 48, 48, 64][(buffer[3] >> 1) & 7];
  let offset = 8 + envelope;
  function readGeometry() {
    if (buffer[offset++] !== 1) throw new Error('Expected little-endian WKB');
    const kind = buffer.readUInt32LE(offset);
    offset += 4;
    const count = buffer.readUInt32LE(offset);
    offset += 4;
    const type = kind % 1000;
    const pointBytes = kind >= 3000 ? 32 : kind >= 1000 ? 24 : 16;
    function readPoints(pointsCount) {
      const track = [];
      for (let i = 0; i < pointsCount; i += 1) {
        track.push(convert(buffer.readDoubleLE(offset), buffer.readDoubleLE(offset + 8)));
        offset += pointBytes;
      }
      if (track.length > 1) outputPolylines.push(track);
    }
    if (type === 2) {
      readPoints(count);
    } else if (type === 3) {
      for (let i = 0; i < count; i += 1) {
        const pointsCount = buffer.readUInt32LE(offset);
        offset += 4;
        readPoints(pointsCount);
      }
    } else if ([5, 6, 9, 11].includes(type)) {
      for (let i = 0; i < count; i += 1) readGeometry();
    } else throw new Error('Unsupported WKB geometry: ' + kind);
  }
  readGeometry();
  if (offset !== buffer.length) throw new Error('Unexpected bytes at end of geometry');
}
const nodes = new Map();
for (const data of database.prepare("SELECT interlis_oid, Numero, geom FROM NoeudReseau").iterate()) {
  const geom = Buffer.from(data.geom);
  const east = geom.readDoubleLE(8);
  const north = geom.readDoubleLE(24);
  nodes.set(data.interlis_oid, { number: data.Numero || 0, point: convert(east, north) });
}
for (const record of database.prepare('SELECT geom, rNoeudDebut, rNoeudFin FROM Segment ORDER BY id').iterate()) {
  const lines = [];
  extract(record, lines);
  if (lines.length !== 1) throw new Error('Expected one line per railway segment');
  const track = lines[0];
  const first = nodes.get(record.rNoeudDebut);
  const last = nodes.get(record.rNoeudFin);
  const delta = (a, b) => Math.hypot(a[0] - b[0], a[1] - b[1]);
  if (delta(track[0], first.point) + delta(track.at(-1), last.point) >
      delta(track.at(-1), first.point) + delta(track[0], last.point)) track.reverse();
  segments.push({ track, record, first, last });
}
database.close();
const boundary = new DatabaseSync(borderPath, { readOnly: true });
const rings = [];
extract(boundary.prepare("SELECT geom FROM tlm_landesgebiet WHERE icc = 'CH'").get(), rings);
boundary.close();

const lines = [
  ...rings.map(ring => 'B\t' + ring.flat().join(' ')),
  ...segments.map(({track, record, first, last}) => ['R', track.flat().join(' '),
    record.rNoeudDebut, record.rNoeudFin, first.number, last.number].join('\t')),
  ...placeRows(namesPath)
];
writeFileSync(output, gzipSync(lines.join('\n')));
console.log(segments.length + ' rail geometries');
