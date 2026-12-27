// The words, rows and figures of Airports and of one airport: what is said only when a flight or a list holds it.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { airportsViews, flown, infoOf, told } from '../../testing/airportsViews.ts';
import { close, source } from '../../testing/dom.ts';
import { loadInsights } from '../../testing/snapshots.ts';

after(close);
const { airportOf, airportsOf, FEW, landingAt, leadSay, shownOf } = await source('/src/stage/insights/airports.ts') as typeof import('./airports.ts');
const full = () => airportsViews.full().view, tab = (view = full()) => airportsOf(view, infoOf)!;
const row = (code: string, view = full()) => tab(view).airports.rows.find((a) => a.code === code)!;
const statsOf = (code: string, view = full()) => view.airports.airports.find((a) => a.code === code)!;

test('H8.2: the sentence says what is new and what is home, each only with its source', () => {
  assert.equal(leadSay(full()), 'XTWA is new. XEXA is home, with 8 visits.');
  const later = full();
  later.today = '2026-02-04';
  assert.equal(leadSay(later), 'XEXA is home, with 8 visits.', '31 days after the first landing nothing is new');
  later.today = '2026-02-03';
  assert.match(leadSay(later)!, /^XTWA is new\./);
  const two = full();
  statsOf('XTWB', two).firstVisit = '2026-01-04';
  assert.match(leadSay(two)!, /^XT\w+ and XT\w+ are new\./);
  const nowhere = full();
  nowhere.airports.home = null;
  assert.equal(leadSay(nowhere), 'XTWA is new.');
  assert.equal(leadSay(airportsViews['one flight']().view), 'XTWA is new. XEXA is home.', 'home without a landing has no count');
  assert.equal(leadSay(airportsViews.imported().view), null);
});

test('H8.2: the count is of recorded flights alone, and the countries go where one is not known', () => {
  assert.deepEqual(tab().top, { title: '7 airports in 4 countries', say: 'XTWA is new. XEXA is home, with 8 visits.', note: '2 more airports only filed, imported from VATSIM' });
  assert.equal(tab(airportsViews['a place not known']().view).top.title, '3 airports');
  assert.deepEqual(tab(airportsViews.imported().view).top, { title: 'Where you have filed', say: 'No recorded visit yet.', note: '5 airports only filed, imported from VATSIM' });
});

test('risk 1: an airport that was only filed is no visit and has no figure, in the list, on the globe and on its page', () => {
  const filed = row('XEXF');
  assert.deepEqual([filed.visits, filed.flights, filed.filed, filed.landing], ['No recorded visit', null, '2 sessions filed, imported from VATSIM', null]);
  for (const a of tab(airportsViews.imported().view).airports.rows) assert.deepEqual([a.visits, a.landing], ['No recorded visit', null]);
  const { globe } = tab().map;
  assert.deepEqual(globe.kinds, [{ code: 'XEXF', kind: 'network' }, { code: 'XTWC', kind: 'network' }]);
  assert.deepEqual(globe.signs, { airport: 'recorded', network: 'only filed, imported from VATSIM' });
  assert.equal(globe.places.find((p) => p.code === 'XTWC')!.figure, 'No recorded visit');
  const page = airportOf(full(), 'XEXF', infoOf)!;
  assert.deepEqual([page.visits, page.figures.length, page.taxi.sub, page.taxi.ways], ['No recorded visit', 0, null, null]);
  // One that was flown to and filed has both, apart from each other.
  assert.deepEqual([row('XEXA').visits, row('XEXA').filed], ['8 visits', '3 sessions filed, imported from VATSIM']);
});

test("risk 2: an airport without a position is listed, not drawn, and named; the core's list helps where no flight recorded one", () => {
  const { map, airports } = tab(airportsViews['a place not known']().view);
  assert.deepEqual(map.globe.places.filter((p) => p.lat === null).map((p) => p.code), ['XEXF']);
  assert.ok(airports.rows.some((a) => a.code === 'XEXF'));
  assert.equal(map.note, 'Not on the globe, as no position is known: XEXF, and so 1 route.');
  assert.match(airports.rows.find((a) => a.code === 'XEXF')!.said, /It has no known position, so it is not on the globe\.$/);
  const listed = tab().map.globe.places.find((p) => p.code === 'XTWC')!;
  assert.deepEqual([listed.lat, listed.lon], [38.8, -9.1]);
  // 0 north 0 east is how one that is not known comes.
  const view = full();
  view.airports.places = view.airports.places.map((p) => (p.code === 'XEXA' ? { ...p, lat: 0, lon: 0 } : p));
  assert.equal(tab(view).map.globe.places.find((p) => p.code === 'XEXA')!.lat, 42.7);
  assert.equal(airportsOf(view, () => null)!.map.globe.places.find((p) => p.code === 'XEXA')!.lat, null);
  const none = tab(airportsViews['imported, no place']().view);
  assert.deepEqual([none.map.globe.places.length, none.map.sub, none.map.note], [0, null, null]);
});

test('risk 3: every airport and every route of the globe stands in the lists with the same count', () => {
  for (const name of ['full', 'a place not known', 'without G', 'one flight', 'around the world', 'imported'] as const) {
    const { map: { globe }, airports, routes } = tab(airportsViews[name]().view);
    assert.deepEqual(globe.places.map((p) => [p.code, p.figure]), airports.rows.map((a) => [a.code, a.visits]), name);
    assert.deepEqual(globe.routes.map((r) => [`${r.a} ${r.b}`, r.figure]), (routes?.rows ?? []).map((r) => [r.id, r.flights]), name);
  }
});

test('the landing: the median G leads with its word and the rate beside it; without a G the rate leads', () => {
  assert.deepEqual(landingAt(statsOf('XEXC'), full()), { by: 'g', figure: '1.17', unit: 'G', word: 'soft', rate: '140 ft/min' });
  const bare = airportsViews['without G']().view;
  assert.deepEqual(row('XEXB', bare).landing, { by: 'rate', figure: '191 ft/min', under: 'in your band' });
  assert.deepEqual(row('XEXE', bare).landing, { by: null, figure: 'Not recorded', under: '' });
  assert.equal(row('XEXA', airportsViews['one flight']().view).landing, null, 'no landing there');
});

test('a median over 1.5 G is firm or hard by the limits of the types that landed there, and has no word where they differ', () => {
  const at = (g: number, keys: string[]) => {
    const view = flown(loadInsights('full'), keys.map(() => ['XEXA', 'XEXB', '2025-12-01', g, 400, 4, 8]));
    view.types = [{ ...view.types[0], key: 'LOW', limit: { ...view.types[0].limit, g: 1.75 } }, { ...view.types[0], key: 'HIGH', limit: { ...view.types[0].limit, g: 2.2 } }];
    view.logbook = view.logbook.map((r, i) => ({ ...r, aircraft: keys[i] }));
    return landingAt(statsOf('XEXB', view), view)!.word;
  };
  assert.equal(at(1.6, ['LOW', 'HIGH']), 'firm');
  assert.equal(at(1.9, ['LOW', 'HIGH']), null);
  assert.equal(at(1.9, ['LOW']), 'hard');
  assert.equal(at(1.75, ['LOW']), 'hard');
  assert.equal(at(1.9, ['HIGH']), 'firm');
  assert.equal(at(1.9, ['NOBODY KNOWS']), null);
  // Judged as it is shown.
  assert.equal(at(1.504, ['LOW']), 'good');
  assert.equal(at(1.196, ['LOW']), 'good');
});

test('the routes: names, the block time, against the plan, what is left out, and a local flight', () => {
  const view = airportsViews['a place not known']().view;
  view.airports.routes[0] = { ...view.airports.routes[0], blockMinutes: { value: 79, counted: 1, of: 2 }, againstPlan: { value: -3, counted: 1, of: 2 } };
  view.airports.routes[2] = { ...view.airports.routes[2], blockMinutes: { value: null, counted: 0, of: 1 }, againstPlan: { value: null, counted: 0, of: 1 } };
  const { rows } = tab(view).routes!;
  assert.deepEqual(rows[0], { id: 'XEXA XEXF', route: 'XEXA to XEXF', names: 'Exampleton to XEXF', flights: '2 flights', block: '1 h 19 min', recorded: true, under: ['1 without a value', '3 min under plan (1 without a value)'] });
  assert.equal(rows[1].route, 'XEXA, local');
  assert.deepEqual([rows[2].block, rows[2].recorded, rows[2].under], ['Not recorded', false, ['no plan to compare']]);
  assert.equal(tab(airportsViews.imported().view).routes, null);
});

test('what is said under the globe', () => {
  assert.equal(row('XEXA').said, 'XEXA, home: 8 visits, 8 flights with XEXB, 4 flights with XEXC, 2 flights with XEXE, 1 flight with XTWA.');
  assert.equal(row('XTWC').said, 'XTWC: no recorded visit, 1 session filed, imported from VATSIM.');
  const view = full();
  view.airports.routes = ['XEXB', 'XEXC', 'XEXD', 'XEXE', 'XTWA', 'XTWB'].map((b) => ({ ...view.airports.routes[0], a: 'XEXA', b, flights: 1 }));
  assert.match(row('XEXA', view).said, /1 flight with XEXE, and 2 more routes\.$/);
});

test('the first rows, with the chosen one also where it stands further down', () => {
  const { rows } = tab().airports, codes = (chosen: string, all = false) => shownOf(rows, chosen, all).map((a) => a.code);
  assert.equal(rows.length, 9);
  assert.equal(codes('XEXA').length, FEW.airports);
  assert.deepEqual(codes(rows[8].code), [...codes('XEXA'), rows[8].code]);
  assert.equal(codes('XEXA', true).length, 9);
});

test('one airport: its figures, and the taxi times of both ways on one scale', () => {
  const page = airportOf(full(), 'XEXA', infoOf)!;
  assert.deepEqual([page.name, page.visits, page.filed], ['Exampleton', '8 visits, first on 2 Apr 2025', '3 sessions filed, imported from VATSIM']);
  assert.deepEqual(page.figures.map((f) => [f.label, f.figure, f.unit, f.note]), [
    ['Median landing', '1.27', 'G, good', 'the median of 8 landings'], ['Median landing rate', '174', 'ft/min', 'the median of 8 landings'], ['Stable by 1,000 ft', '7 of 8', undefined, 'approaches here'],
    ['Taxi in, median', '6', 'min', '10 min out, in: 1 without a value'],
  ]);
  assert.equal(page.taxi.sub, 'Median 6 min in, 10 min out; in: 1 without a value.');
  const [into, out] = page.taxi.ways!.map((w) => w.chart!);
  assert.deepEqual(into.ticks, out.ticks);
  assert.deepEqual(into.columns.map((c) => c.figure).slice(2, 4), ['8 min', 'Not recorded']);
  assert.equal(into.columns[3].value, null);
  assert.equal(airportOf(full(), 'XNON', infoOf), null);
  assert.equal(airportOf(full(), undefined, infoOf), null);
});

test('one airport with little: no landing yet, one visit, and a way that was never recorded', () => {
  const left = airportOf(airportsViews['one flight']().view, 'XEXA', infoOf)!;
  assert.deepEqual(left.figures.map((f) => f.sign), ['No landing yet', 'No landing yet', 'No landing yet']);
  assert.equal(left.figures[2].note, '11 min out');
  assert.equal(airportOf(full(), 'XEXE', infoOf)!.taxi.ways, null);
  const view = full(), a = statsOf('XEXA', view);
  a.log = a.log.map((v) => ({ ...v, out: null }));
  a.taxiOut = told([null]);
  const [into, out] = airportOf(view, 'XEXA', infoOf)!.taxi.ways!;
  assert.ok(into.chart);
  assert.deepEqual([out.chart, out.none], [null, 'No taxi out was recorded here.']);
  a.stable = { stable: 0, judged: 0, cantTell: 8 };
  assert.equal(airportOf(view, 'XEXA', infoOf)!.figures.find((f) => f.id === 'stable')!.sign, 'Not judged');
});

test('how it is measured: what is counted, how a G is read and the limits of the types that landed there', () => {
  const { map, airports, routes } = tab(), one = airportOf(full(), 'XEXA', infoOf)!;
  assert.match(map.how.measure.source, /VATSIM's public history, imported/);
  for (const { measure } of [airports.how, one.how]) assert.match(measure.method, /A visit is a landing there[.,].*G is the highest the sim reported.*hard from/);
  assert.match(one.how.measure.method, /judged at 1,000 ft above your touchdown point\. Taxi in is landing to on blocks\. Taxi out is off blocks to take-off\./);
  assert.match(routes!.how.measure.method, /^Flights per pair of airports in both directions, and the median block time against the plan's\./);
  assert.doesNotMatch(airportOf(airportsViews['one flight']().view, 'XEXA', infoOf)!.how.measure.method, /hard from/, 'nobody landed there');
});

test('nothing at all: no flight and no import', () => { assert.equal(airportsOf(airportsViews.none().view, infoOf), null); });
