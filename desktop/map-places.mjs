import { readFileSync } from 'node:fs';
export function convert(east, north) {
  const e = (east - 2600000) / 1000000;
  const n = (north - 1200000) / 1000000;
  const lon = 2.6779094 + 4.728982 * e + 0.791484 * e * n + 0.1306 * e * n * n - 0.0436 * e ** 3;
  const lat = 16.9023892 + 3.238272 * n - 0.270978 * e * e - 0.002528 * n * n - 0.0447 * e * e * n - 0.0140 * n ** 3;
  return [Math.round(lon * 1000000 / .36), Math.round(lat * 1000000 / .36)];
}

export function placeRows(namesPath) {
  const names = new Map();
  for (const row of readFileSync(namesPath, 'utf8').split('\n')) {
    const fields = row.split(';');
    if (fields.length !== 15 || !fields[8].includes('SIEDLUNG')) continue;
    const population = fields[11].startsWith("<") ? 1 : Number(fields[11].replaceAll("'", "").match(/\d+/)?.[0]);
    const east = Number(fields[12]);
    const north = Number(fields[13]);
    if (!Number.isFinite(population) || !east || !north || !fields[1]) continue;
    const name = fields[1].replace(/^"|"$/g, '');
    const point = convert(east, north);
    const key = name + '|' + Math.round(east / 160) + '|' + Math.round(north / 160);
    if (!names.has(key) || names.get(key).population < population) names.set(key, { name, point, population });
  }
  const places = [...names.values()].sort((a, b) => b.population - a.population);
  return places.map(({name, point, population}) => ['P', ...point, population, name].join('\t'));
}
