// Builds wayPoint's airport file from OurAirports (https://ourairports.com/data/), which is released to the Public Domain.
//
//   node tools/airports/build-airports.mjs <airports.csv> <countries.csv> [--date YYYY-MM-DD] [--out <file.tsv.gz>]
//
// Download the two files from https://davidmegginson.github.io/ourairports-data/ first; --date is the day they were
// published (the Last-Modified of airports.csv). The default output is the file the core reads at start-up.
//
// Kept: large, medium and small airports and seaplane bases with a 4-letter ICAO code (icao_code, else gps_code, else
// ident). Fields: ICAO, IATA, name, municipality, ISO country, latitude, longitude, type. Countries: code and name.
import { readFileSync, writeFileSync } from 'node:fs';
import { dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { gzipSync } from 'node:zlib';

const kinds = { large_airport: 'L', medium_airport: 'M', small_airport: 'S', seaplane_base: 'W' };
const icaoShape = /^[A-Z]{4}$/;
const iataShape = /^[A-Z0-9]{3}$/;

/** RFC 4180 rows: quoted fields may hold commas, doubled quotes and line breaks. */
export function parseCsv(text) {
  const rows = [];
  let row = [], field = '', quoted = false;
  for (let i = 0; i < text.length; i++) {
    const c = text[i];
    if (quoted) {
      if (c === '"') {
        if (text[i + 1] === '"') { field += '"'; i++; } else quoted = false;
      } else field += c;
    } else if (c === '"') quoted = true;
    else if (c === ',') { row.push(field); field = ''; }
    else if (c === '\n' || c === '\r') {
      if (c === '\r' && text[i + 1] === '\n') i++;
      row.push(field); rows.push(row); row = []; field = '';
    } else field += c;
  }
  if (field !== '' || row.length) { row.push(field); rows.push(row); }
  return rows.filter((r) => r.length > 1 || r[0] !== '');
}

const records = (text) => {
  const [head, ...rest] = parseCsv(text);
  return rest.map((r) => Object.fromEntries(head.map((h, i) => [h, r[i] ?? ''])));
};

// A tab or a line break in a name would break the file's own lines.
const clean = (s) => s.replace(/[\t\r\n]+/g, ' ').trim();
const coord = (s) => (Number.isFinite(Number(s)) && s !== '' ? Number(Number(s).toFixed(4)) : null);

/** The airports that are kept, by their code: the ident the source knows each by, and its row of the file. */
function keep(airportsCsv) {
  const seen = new Map();
  const rank = { L: 0, M: 1, S: 2, W: 3 };
  for (const a of records(airportsCsv)) {
    const type = kinds[a.type];
    if (!type) continue;
    const icao = [a.icao_code, a.gps_code, a.ident].map((c) => c.trim().toUpperCase()).find((c) => icaoShape.test(c));
    if (!icao) continue;
    const lat = coord(a.latitude_deg), lon = coord(a.longitude_deg);
    if (lat === null || lon === null) continue;
    const iata = iataShape.test(a.iata_code.trim().toUpperCase()) ? a.iata_code.trim().toUpperCase() : '';
    const row = [icao, iata, clean(a.name), clean(a.municipality), a.iso_country.trim().toUpperCase(), lat, lon, type];
    // Two entries with one code: the larger airport stays.
    const held = seen.get(icao);
    if (!held || rank[type] < rank[held.row[7]]) seen.set(icao, { ident: a.ident.trim().toUpperCase(), row });
  }
  return seen;
}

/** The code wayPoint has for an airport, by its ident: the source's other files name an airport by that, and it is not always the code. */
export const codesByIdent = (airportsCsv) => new Map([...keep(airportsCsv)].map(([icao, a]) => [a.ident, icao]));

/** The trimmed file as text: a header line, the countries, then one airport per line, sorted by code. */
export function build(airportsCsv, countriesCsv, date) {
  const countries = records(countriesCsv).filter((c) => /^[A-Z]{2}$/.test(c.code)).map((c) => `${c.code}\t${clean(c.name)}`);
  const airports = [...keep(airportsCsv).values()].map((a) => a.row).sort((x, y) => (x[0] < y[0] ? -1 : 1)).map((r) => r.join('\t'));
  return [
    `# wayPoint airports from OurAirports (ourairports.com/data), Public Domain. Source date ${date}. ${airports.length} airports.`,
    '# countries',
    ...countries,
    '# airports: icao iata name city country lat lon type(L large, M medium, S small, W seaplane base)',
    ...airports,
    '',
  ].join('\n');
}

const main = process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url);
if (main) {
  const args = process.argv.slice(2);
  const opt = (n) => { const i = args.indexOf(`--${n}`); return i >= 0 ? args[i + 1] : undefined; };
  const [airports, countries] = args.filter((a, i) => !a.startsWith('--') && !args[i - 1]?.startsWith('--'));
  if (!airports || !countries) {
    console.error('usage: node build-airports.mjs <airports.csv> <countries.csv> [--date YYYY-MM-DD] [--out file.tsv.gz]');
    process.exit(2);
  }
  const date = opt('date') ?? new Date().toISOString().slice(0, 10);
  const out = opt('out') ?? join(dirname(fileURLToPath(import.meta.url)), '..', '..', 'src', 'WayPoint.Core', 'Airports', 'airports.tsv.gz');
  const text = build(readFileSync(airports, 'utf8'), readFileSync(countries, 'utf8'), date);
  const gz = gzipSync(Buffer.from(text, 'utf8'), { level: 9 });
  writeFileSync(out, gz);
  console.log(`${out}: ${text.split('\n').length} lines, ${gz.length} bytes gzip, source date ${date}`);
}
