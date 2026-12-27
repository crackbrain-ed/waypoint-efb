// The flights as a table to take away: what a cell may do in a spreadsheet, and what is in it at all.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { LogRow } from '../../state.ts';
import { told20 } from '../../testing/logbookViews.ts';
import { howFlights } from '../logbook.ts';
import { columns, csvOf } from './csv.ts';

/** As a spreadsheet reads it. */
const read = (csv: string) => csv.split('\r\n').map((line) => [...line.matchAll(/(?:^|,)(?:"((?:[^"]|"")*)"|([^,]*))/g)].map((m) => m[1]?.replaceAll('""', '"') ?? m[2]));
const names = columns.map(([name]) => name), one = (more: Partial<LogRow>) => { const view = told20(), [, cells] = read(csvOf({ ...view, logbook: [{ ...view.logbook[0], ...more }] })); return (name: string) => cells[names.indexOf(name)]; };

test('risk 1: no text begins a formula or a cell of its own, and a number stays one', () => {
  for (const bad of ['=1+1', '+1', '-1', '@A1', '\t=1+1', '\r\n=1+1', ' =1+1', '\uff1d1+1']) assert.equal(one({ callsign: bad })('Callsign'), `'${bad.trim()}`, JSON.stringify(bad));
  for (const inside of ['A\t=1', 'A\n=1', 'A\r=1', 'A\u2028=1']) assert.equal(one({ registration: inside })('Registration'), 'A =1');
  for (const sign of ['=', '+', '-', '@', '\uff1d', '\uff0b', '\uff0d', '\uff20']) {
    const typed = `${sign}1+1`, cell = one({ date: typed, from: typed, to: null, landedAt: typed, plannedTo: typed, callsign: typed, registration: typed, aircraft: typed, runway: typed });
    for (const name of ['Date', 'From', 'To', 'Planned to', 'Callsign', 'Registration', 'Type', 'Runway']) assert.equal(cell(name), `'${typed}`, name);
  }
  const odd = one({ aircraft: 'An "odd", type', callsign: 'x;=1+1;=2', registration: 'A\t\tB\tC\r\nD' });
  assert.deepEqual([odd('Type'), odd('Block (min)'), odd('Callsign'), odd('Registration')], ['An "odd", type', '52', 'x,=1+1,=2', 'A B C D']);
  assert.equal(one({ aircraft: '"odd" type' })('Type'), '"odd" type');
  // Split there by a spreadsheet, whatever stands in quotes in the middle of a line.
  assert.doesNotMatch(csvOf({ ...told20(), logbook: [{ ...told20().logbook[0], callsign: 'x;=1+1' }] }), /;/);
  assert.equal(one({ side: -20, measures: told20().measures.map((m) => (m === 'airTime' ? -7 : null)) })('Air time over the plan without wind (min)'), '-7');
});

test('risk 2: the columns are these, all are named in the measure, and nothing of the person is in the copy', () => {
  assert.deepEqual(names, [
    'Date', 'From', 'To', 'Planned to', 'Callsign', 'Registration', 'Type', 'Block (min)', 'Touchdown (G)', 'Landing', 'Landing rate (ft/min)', 'Landing score', 'Flight score', 'Stable at 1000 ft', 'Stable at 500 ft', 'Runway', 'Past the threshold (ft)',
    'Off the centreline (ft)', 'Side of the centreline', 'Place on the runway', 'Wind across (kt)', 'Speed over touchdown speed at 1000 ft (kt)', 'Start of descent after the plan (min)', 'Air time over the plan without wind (min)', 'Dispatch to off blocks (min)', 'What stood out',
  ]);
  const view = told20();
  assert.ok(howFlights(view).measure.method.includes(`The columns: ${names.join(', ')}.`));
  // Whatever else a row or the book holds stays out of it.
  const secret = { networkId: '900000777', account: 'example-account', name: 'Example Pilotname', file: 'C:\\Example\\flights.db', token: 'example-token', note: 'an example note' };
  const text = csvOf({ ...view, ...secret, logbook: view.logbook.map((r) => ({ ...r, id: 'example-id', ...secret })) } as typeof view);
  for (const value of [...Object.values(secret), 'example-id']) assert.ok(!text.includes(value), value);
});

test('each flight has its row: ISO days, a point in a number in every language, and empty where it is not known', () => {
  const german = Number.prototype.toLocaleString;
  Number.prototype.toLocaleString = () => '1,24';
  try {
    const [head, ...rows] = read(csvOf(told20()));
    assert.deepEqual([head, rows.length, new Set(rows.map((r) => r.length)).size], [names, 20, 1]);
    const cell = (row: number, name: string) => rows[row][names.indexOf(name)];
    assert.deepEqual([cell(0, 'Date'), cell(0, 'Touchdown (G)'), cell(0, 'Start of descent after the plan (min)'), cell(0, 'What stood out')], ['2026-01-10', '1.24', '6', 'Start of descent']);
    assert.deepEqual([cell(5, 'To'), cell(5, 'Planned to'), cell(2, 'What stood out'), cell(10, 'What stood out')], ['XEXC', 'XEXB', '', 'too few flights']);
    assert.deepEqual(['Touchdown (G)', 'Landing', 'Landing rate (ft/min)', 'Landing score'].map((name) => cell(8, name)), ['', '', '', '']);
    const empty = one({ from: null, to: null, landedAt: null, plannedTo: null, callsign: null, registration: null, aircraft: null, blockMinutes: null, g: null, word: null, rate: null, landing: { state: 'partsOnly', number: null }, flight: { state: 'none', number: null }, stable1000: null, stable500: null, runway: null, side: null, exact: null, across: null, stoodOut: 'waits', measures: told20().measures.map(() => null) });
    assert.deepEqual(names.filter((name) => empty(name)), ['Date']);
    assert.deepEqual([one({ stable1000: false })('Stable at 1000 ft'), one({ side: -12, exact: false })('Side of the centreline'), one({ exact: false })('Place on the runway')], ['no', 'left', 'about']);
  } finally { Number.prototype.toLocaleString = german; }
});
