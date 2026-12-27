// The generator on a small invented sample: what it keeps, refuses and writes.
import assert from 'node:assert/strict';
import { spawnSync } from 'node:child_process';
import { existsSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { gunzipSync, gzipSync } from 'node:zlib';
import { build, codesOf, told } from './build-runways.mjs';

const head = '"id","airport_ref","airport_ident","length_ft","width_ft","surface","lighted","closed","le_ident","le_latitude_deg","le_longitude_deg","le_elevation_ft","le_heading_degT","le_displaced_threshold_ft","he_ident","he_latitude_deg","he_longitude_deg","he_elevation_ft","he_heading_degT","he_displaced_threshold_ft"';
const good = { icao: 'XEXA', length: '8000', width: '150', surface: 'ASP', closed: '0', le: ['06', '10', '20', '66.5', '300'], he: ['24', '10.0087', '20.0204', '246.5', ''] };
const row = (change = {}) => {
  const r = { ...good, ...change };
  const e = ([name, lat, lon, heading, displaced]) => `"${name}",${lat},${lon},12,${heading},${displaced}`;
  return `1,2,"${r.icao}",${r.length},${r.width},"${r.surface}",1,${r.closed},${e(r.le)},${e(r.he)}`;
};
const airportsHead = '"id","ident","type","name","latitude_deg","longitude_deg","iso_country","municipality","icao_code","iata_code","gps_code"';
const airport = (ident, icao = '', gps = '', type = 'large_airport') => `1,"${ident}","${type}","Example",10,20,"XA","Exampleton","${icao}","","${gps}"`;
const csv = (...rows) => [airportsHead, ...rows].join('\n');
const airports = csv(airport('XEXA', 'XEXA'), airport('XEXB', 'XEXB', '', 'small_airport'), airport('XEXC', 'XEXC'));
const shipped = '# wayPoint airports\n# countries\nXA\tExampleland\n# airports\nXEXA\t\tExample\t\tXA\t10\t20\tL\nXEXB\t\tOther\t\tXA\t1\t2\tS\n';
const from = (list, ...rows) => build([head, ...rows].join('\n'), list, codesOf(shipped), '2026-01-01');
const made = (...rows) => from(airports, ...rows);
const lines = (b) => b.text.split('\n').filter((l) => /^[A-Z]{4}\t/.test(l));
const le = (at, value) => ({ le: good.le.with(at, value) });

test('a runway has its airport, size and both ends, and what the source leaves empty stays empty', () => {
  const b = made(row(), row({ icao: 'XEXB', length: '', width: '', surface: '', le: ['18L', '1.1234567', '2', '', ''], he: ['36R', '1.1', '2', '', ''] }));
  assert.match(b.text.split('\n')[0], /OurAirports.*Public Domain\. Source date 2026-01-01\. 2 runways\.$/);
  assert.deepEqual(lines(b).map((l) => l.split('\t')), [
    ['XEXA', '8000', '150', 'ASP', '06', '10', '20', '66.5', '300', '24', '10.0087', '20.0204', '246.5', ''],
    ['XEXB', '', '', '', '18L', '1.123457', '2', '', '', '36R', '1.1', '2', '', ''],
  ]);
  assert.equal(b.turned, 0);
});

test('a closed runway, one without two positions and one of an airport wayPoint does not ship are left out', () => {
  const b = made(row(), row({ closed: '1' }), row(le(1, '')), row({ he: good.he.with(2, '') }), row({ icao: 'XEXC' }), row({ icao: 'XA' }));
  assert.equal(b.runways, 1);
  assert.deepEqual([b.left.closed, b.left.noPosition], [1, 2]);
});

test('a runway goes to the code of its airport, whatever ident the source knows it by', () => {
  const owners = (...list) => lines(from(csv(...list), row({ icao: 'XA-0001', length: '7000' }), row({ icao: 'XEXA', length: '3000' }))).map((l) => l.split('\t').slice(0, 2));
  // The ident XEXA is another airport here: it has no code of its own, or the shipped code XEXB.
  assert.deepEqual(owners(airport('XA-0001', 'XEXA'), airport('XEXA', '', '', 'heliport')), [['XEXA', '7000']]);
  assert.deepEqual(owners(airport('XA-0001', 'XEXA'), airport('XEXA', 'XEXB')), [['XEXA', '7000'], ['XEXB', '3000']]);
  assert.deepEqual(owners(airport('XA-0001', '', 'XEXA'), airport('XEXA', 'XEXB')), [['XEXA', '7000'], ['XEXB', '3000']]);
  // Two with one code: the larger airport has it, as in the airport file.
  assert.deepEqual(owners(airport('XEXA', '', '', 'small_airport'), airport('XA-0001', 'XEXA')), [['XEXA', '7000']]);
});

test('wrong rows are refused, and the generator says how many', () => {
  for (const [why, change] of [
    ['position', le(1, '90.1')], ['position', le(2, '-181')], ['position', le(1, 'north')],
    ['length', { length: '499' }], ['length', { length: '25001' }], ['length', { length: 'long' }],
    ['samePlace', { he: ['24', '10', '20', '246.5', ''] }], ['samePlace', { he: ['24', '10.0001', '20.0001', '246.5', ''] }],
    ['value', le(3, '361')], ['value', le(4, '-1')], ['value', { width: '-5' }],
    ['name', le(0, '<b>')], ['name', le(0, '6')], ['name', le(0, '37')], ['name', le(0, '00')], ['name', le(0, '06X')], ['name', le(0, 'H1')], ['name', le(0, 'N')],
  ]) {
    const b = made(row(change));
    assert.equal(b.runways, 0, JSON.stringify(change));
    assert.equal(b.left[why], 1, JSON.stringify(change));
  }
  assert.equal(made(row({ length: '500' }), row({ icao: 'XEXB', length: '25000' })).runways, 2);
  const words = told(made(row(), row(), row(le(1, '91')), row({ length: '1' }), row(le(0, '<b>'))));
  assert.match(words, /^1 runways of 1 airports, 1 shipped airports without one$/m);
  assert.match(words, /refused: 1 by the name, 1 by the position, 1 by the length, 0 by .*, 0 with both ends in the same place, 1 there twice/);
});

test('ends that were swapped in the source are counted, so that a person can look', () => {
  assert.equal(made(row({ le: ['06', '10.0087', '20.0204', '66.5', ''], he: ['24', '10', '20', '246.5', ''] })).turned, 1);
});

test('a surface has no markup, no tab and no more than 40 characters', () => {
  const surface = (s) => lines(made(row({ surface: s })))[0].split('\t')[3];
  assert.equal(surface('<b>Grass</b>\t& gravel'), 'b Grass /b gravel');
  assert.equal(surface('x'.repeat(500)).length, 40);
});

test('another file is not taken for the runways', () => {
  assert.throws(() => build('"id","ident"\n1,"XEXA"', airports, codesOf(shipped), '2026-01-01'), /not the runways file/);
  assert.throws(() => build('', airports, codesOf(shipped), '2026-01-01'), /not the runways file/);
  assert.throws(() => from([head, row()].join('\n'), row()), /not the airports file/);
});

test('the command writes the packed file, and asks for the date of the source', () => {
  const folder = mkdtempSync(join(tmpdir(), 'wp-runways-'));
  try {
    const [runways, list, known, out] = ['runways.csv', 'airports.csv', 'airports.tsv.gz', 'out.tsv.gz'].map((f) => join(folder, f));
    writeFileSync(runways, `${head}\n${row()}\n`);
    writeFileSync(known, gzipSync(shipped));
    writeFileSync(list, airports);
    const run = (...more) => spawnSync(process.execPath, [fileURLToPath(new URL('build-runways.mjs', import.meta.url)), runways, list, '--shipped', known, '--out', out, ...more], { encoding: 'utf8' });
    assert.equal(run().status, 2);
    assert.ok(!existsSync(out));
    const r = run('--date', '2026-01-01');
    assert.equal(r.status, 0, r.stderr);
    assert.match(r.stdout, /1 runways of 1 airports/);
    assert.equal(gunzipSync(readFileSync(out)).toString('utf8'), made(row()).text);
  } finally { rmSync(folder, { recursive: true, force: true }); }
});
