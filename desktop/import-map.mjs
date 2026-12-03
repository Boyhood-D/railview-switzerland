import { DatabaseSync } from 'node:sqlite';
import { readFileSync, writeFileSync } from 'node:fs';
import { gzipSync } from 'node:zlib';

const [railPath, namesPath, borderPath, output] = process.argv.slice(2);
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

function convert(east, north) {
  const e = (east - 2600000) / 1000000;
  const n = (north - 1200000) / 1000000;
  const lon = 2.6779094 + 4.728982 * e + 0.791484 * e * n + 0.1306 * e * n * n - 0.0436 * e ** 3;
  const lat = 16.9023892 + 3.238272 * n - 0.270978 * e * e - 0.002528 * n * n - 0.0447 * e * e * n - 0.0140 * n ** 3;
  return [Math.round(lon * 1000000 / .36), Math.round(lat * 1000000 / .36)];
}

const names = new Map();
for (const row of readFileSync(namesPath, 'utf8').split('\n')) {
  const fields = row.split(';');
  if (fields.length !== 15 || !fields[8].includes('SIEDLUNG')) continue;
  const population = Number(fields[11].replaceAll("'", '').match(/\d+/)?.[0]);
  const east = Number(fields[12]);
  const north = Number(fields[13]);
  if (fields[11].startsWith('<') || !Number.isFinite(population) || !east || !north || population < 20) continue;
  const name = fields[1].replace(/^"|"$/g, '');
  const point = convert(east, north);
  const key = name + '|' + Math.round(east / 450) + '|' + Math.round(north / 450);
  if (!names.has(key) || names.get(key).population < population) names.set(key, { name, point, population });
}
const places = [...names.values()].sort((a, b) => b.population - a.population);
const lines = [
  ...rings.map(ring => 'B\t' + ring.flat().join(' ')),
  ...segments.map(({track, record, first, last}) => ['R', track.flat().join(' '),
    record.rNoeudDebut, record.rNoeudFin, first.number, last.number].join('\t')),
  ...places.map(({name, point, population}) => ['P', ...point, population, name].join('\t'))
];
writeFileSync(output, gzipSync(lines.join('\n')));
console.log(segments.length + ' rail geometries, ' + places.length + ' populated places');
