// The generator on a small invented sample: what it keeps, drops and writes.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { build, codesByIdent, parseCsv } from './build-airports.mjs';

const head = '"id","ident","type","name","latitude_deg","longitude_deg","elevation_ft","continent","iso_country","iso_region","municipality","scheduled_service","icao_code","iata_code","gps_code","local_code","home_link","wikipedia_link","keywords"';
const sample = [
  head,
  '1,"XEXA","large_airport","Example ""Intl"", Main",-35.0,-25.0,10,"EU","XA","XA-1","Example City","yes","XEXA","EXA","XEXA",,,,',
  '2,"00XA","small_airport","Strip with a GPS code",10.123456,20.654321,0,"EU","XA","XA-1","Farm","no",,,"XEXD",,,,',
  '3,"XEXH","heliport","A heliport",1,2,0,"EU","XA","XA-1","Pad","no","XEXH",,,,,,',
  '4,"X1","small_airport","No four-letter code",1,2,0,"EU","XA","XA-1","Nowhere","no",,,"X1Y2",,,,',
  '5,"XEXC","closed","Closed one",1,2,0,"EU","XA","XA-1","Gone","no","XEXC",,,,,,',
  '6,"XEXW","seaplane_base","Example Water\tBase",3,4,0,"EU","XB","XB-1","Harbour","no","XEXW",,,,,,',
  '7,"XEXA","small_airport","A second XEXA",5,6,0,"EU","XA","XA-1","Elsewhere","no",,,"XEXA",,,,',
].join('\n');
const countries = '"id","code","name","continent","wikipedia_link","keywords"\n1,"XA","Exampleland","EU",,\n2,"XB","Otherland","EU",,\n';

test('the CSV parser keeps quoted commas and doubled quotes', () => {
  assert.deepEqual(parseCsv('a,"b, ""c""",d\n1,2,3\n'), [['a', 'b, "c"', 'd'], ['1', '2', '3']]);
});

test('the generator keeps airports with a four-letter ICAO code, of the four kinds, and the larger of two with one code', () => {
  const lines = build(sample, countries, '2026-01-01').split('\n');
  assert.match(lines[0], /OurAirports.*Public Domain\. Source date 2026-01-01\. 3 airports\./);
  const rows = lines.filter((l) => /^[A-Z]{4}\t/.test(l));
  assert.deepEqual(rows.map((r) => r.split('\t')[0]), ['XEXA', 'XEXD', 'XEXW']);
  assert.deepEqual(rows[0].split('\t'), ['XEXA', 'EXA', 'Example "Intl", Main', 'Example City', 'XA', '-35', '-25', 'L']);
  assert.deepEqual(rows[1].split('\t'), ['XEXD', '', 'Strip with a GPS code', 'Farm', 'XA', '10.1235', '20.6543', 'S']);
  assert.equal(rows[2].split('\t')[2], 'Example Water Base');
  assert.ok(lines.includes('XA\tExampleland'));
  assert.deepEqual([...codesByIdent(sample)], [['XEXA', 'XEXA'], ['00XA', 'XEXD'], ['XEXW', 'XEXW']]);
});
