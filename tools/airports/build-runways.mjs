// Builds wayPoint's runway file from OurAirports (https://ourairports.com/data/), which is released to the Public Domain.
//
//   node tools/airports/build-runways.mjs <runways.csv> <airports.csv> --date YYYY-MM-DD [--shipped <airports.tsv.gz>] [--out <file.tsv.gz>]
//
// Download the two files of the same day from https://davidmegginson.github.io/ourairports-data/ first; --date is the day
// they were published (the Last-Modified of runways.csv). They do not go into the repository. The runways name an airport
// by its ident, and airports.csv says which code that is. The default output is the file the core reads when it is first
// asked for a runway; --shipped is the file build-airports.mjs made, whose airports are the only ones kept.
//
// One line per runway: ICAO, length, width, surface, then for each of its two ends the name, latitude, longitude, true
// heading and displaced threshold. Feet and degrees. A field the source leaves empty stays empty.
// Left out: a closed runway, one without two positions, and one with a value that can't be right. How many is printed.
import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { gunzipSync, gzipSync } from 'node:zlib';
import { codesByIdent, parseCsv } from './build-airports.mjs';

/** The packed file stays under this. */
export const maxPacked = 1_000_000;
// The same limits as in RunwayDirectory.cs, which reads the file.
const limits = { shortest: 500, longest: 25_000, widest: 1_000, samePlace: 250 };
const nameShape = /^(0[1-9]|[12][0-9]|3[0-6])[LCR]?$/;
const end = (e) => ['ident', 'latitude_deg', 'longitude_deg', 'heading_degT', 'displaced_threshold_ft'].map((f) => `${e}_${f}`);
const needed = ['airport_ident', 'length_ft', 'width_ft', 'surface', 'closed', ...end('le'), ...end('he')];

/** '' for an empty field, null for one that is no number or outside what it can be. */
const number = (s, min, max, digits = 1) => {
  if (s.trim() === '') return '';
  const n = Number(s);
  return n >= min && n <= max ? Number(n.toFixed(digits)) : null;
};
// Words only: nothing that could be read as markup or break the file's own lines.
const surfaceOf = (s) => s.replace(/[^A-Za-z0-9 ,.()/+-]+/g, ' ').replace(/ +/g, ' ').trim().slice(0, 40).trim();

const rad = Math.PI / 180;
const feet = (a, b) => {
  const y = b.lat - a.lat, x = (((b.lon - a.lon + 540) % 360) - 180) * Math.cos(a.lat * rad);
  return Math.hypot(x, y) * 60 * 6076.12;
};
const bearing = (a, b) => {
  const dLon = (b.lon - a.lon) * rad, la = a.lat * rad, lb = b.lat * rad;
  return Math.atan2(Math.sin(dLon) * Math.cos(lb), Math.cos(la) * Math.sin(lb) - Math.sin(la) * Math.cos(lb) * Math.cos(dLon)) / rad;
};
const apart = (a, b) => Math.abs(((a - b) % 360 + 540) % 360 - 180);

/** The codes of the airports in the text build-airports.mjs wrote. */
export const codesOf = (shipped) => new Set(shipped.split('\n').filter((l) => /^[A-Z]{4}\t/.test(l)).map((l) => l.slice(0, 4)));

/** The trimmed file as text, and how many runways of the shipped airports were left out and why. */
export function build(runwaysCsv, airportsCsv, shipped, date) {
  const [head, ...rows] = parseCsv(runwaysCsv);
  const at = Object.fromEntries((head ?? []).map((h, i) => [h.replace(/^\uFEFF/, ''), i]));
  const missing = needed.filter((n) => !(n in at));
  if (missing.length) throw new Error(`not the runways file, it has no ${missing.join(', ')}`);

  const codes = codesByIdent(airportsCsv);
  if (!codes.size) throw new Error('not the airports file, it has no airport');

  const left = { closed: 0, noPosition: 0, name: 0, position: 0, length: 0, value: 0, samePlace: 0, twice: 0 };
  const kept = new Map();
  let turned = 0;
  for (const row of rows) {
    const r = (name) => row[at[name]] ?? '';
    const icao = codes.get(r('airport_ident').trim().toUpperCase());
    if (!icao || !shipped.has(icao)) continue;
    if (r('closed').trim() !== '0' && r('closed').trim() !== '') { left.closed++; continue; }
    const ends = ['le', 'he'].map((e) => {
      const [name, lat, lon, heading, displaced] = end(e).map(r);
      return { name: name.trim().toUpperCase(), lat: number(lat, -90, 90, 6), lon: number(lon, -180, 180, 6),
        heading: number(heading, 0, 360), displaced: number(displaced, 0, limits.longest) };
    });
    const [a, b] = ends;
    const length = number(r('length_ft'), limits.shortest, limits.longest);
    // The source writes 0 for a width nobody gave.
    const width = Number(r('width_ft')) === 0 ? '' : number(r('width_ft'), 1, limits.widest);
    const why = ends.some((e) => e.lat === '' || e.lon === '') ? 'noPosition'
      : ends.some((e) => !nameShape.test(e.name)) ? 'name'
      : ends.some((e) => e.lat === null || e.lon === null) ? 'position'
      : length === null ? 'length'
      : width === null || ends.some((e) => e.heading === null || e.displaced === null) ? 'value'
      : feet(a, b) < limits.samePlace ? 'samePlace'
      : kept.has(`${icao} ${a.name} ${b.name}`) ? 'twice' : null;
    if (why) { left[why]++; continue; }
    if ((a.heading !== '' && apart(a.heading, bearing(a, b)) > 20) || (b.heading !== '' && apart(b.heading, bearing(b, a)) > 20)) turned++;
    kept.set(`${icao} ${a.name} ${b.name}`,
      [icao, length, width, surfaceOf(r('surface')), ...ends.flatMap((e) => [e.name, e.lat, e.lon, e.heading, e.displaced])].join('\t'));
  }
  const runways = [...kept.keys()].sort().map((k) => kept.get(k));
  const text = [
    `# wayPoint runways from OurAirports (ourairports.com/data), Public Domain. Source date ${date}. ${runways.length} runways.`,
    '# icao length width surface, then twice: name lat lon trueHeading displacedThreshold (feet, degrees)',
    ...runways,
    '',
  ].join('\n');
  const airports = new Set(runways.map((l) => l.slice(0, 4))).size;
  return { text, runways: runways.length, airports, without: shipped.size - airports, left, turned };
}

/** What was left out, in words. */
export const told = ({ runways, airports, without, left, turned }) => [
  `${runways} runways of ${airports} airports, ${without} shipped airports without one`,
  `left out: ${left.closed} closed, ${left.noPosition} without two positions`,
  `refused: ${left.name} by the name, ${left.position} by the position, ${left.length} by the length, ${left.value} by the width, heading or displaced threshold, `
    + `${left.samePlace} with both ends in the same place, ${left.twice} there twice`,
  `kept, but the heading is over 20 degrees off its own two positions: ${turned}`,
].join('\n');

const main = process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url);
if (main) {
  const args = process.argv.slice(2);
  const opt = (n) => { const i = args.indexOf(`--${n}`); return i >= 0 ? args[i + 1] : undefined; };
  const [csv, airports] = args.filter((a, i) => !a.startsWith('--') && !args[i - 1]?.startsWith('--'));
  const date = opt('date');
  if (!csv || !airports || !/^\d{4}-\d{2}-\d{2}$/.test(date ?? '')) {
    console.error('usage: node build-runways.mjs <runways.csv> <airports.csv> --date YYYY-MM-DD [--shipped airports.tsv.gz] [--out file.tsv.gz]');
    process.exit(2);
  }
  const folder = join(dirname(fileURLToPath(import.meta.url)), '..', '..', 'src', 'WayPoint.Core', 'Airports');
  const out = opt('out') ?? join(folder, 'runways.tsv.gz');
  const shipped = gunzipSync(readFileSync(opt('shipped') ?? join(folder, 'airports.tsv.gz'))).toString('utf8');
  const built = build(readFileSync(csv, 'utf8'), readFileSync(airports, 'utf8'), codesOf(shipped), date);
  const gz = gzipSync(Buffer.from(built.text, 'utf8'), { level: 9 });
  console.log(told(built));
  if (gz.length >= maxPacked) {
    console.error(`${gz.length} bytes gzip is over the limit of ${maxPacked}: nothing written`);
    process.exit(1);
  }
  writeFileSync(out, gz);
  console.log(`${out}: ${gz.length} bytes gzip, source date ${date}`);
}
