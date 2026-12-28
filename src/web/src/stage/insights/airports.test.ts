// The words, rows and figures of Airports and of one airport: what is said only when a flight or a list holds it.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { airportsViews, BESIDE, flown, infoOf, stillToCome, told } from '../../testing/airportsViews.ts';
import { close, source } from '../../testing/dom.ts';
import { airport } from '../../testing/passportViews.ts';
import { loadInsights } from '../../testing/snapshots.ts';

after(close);
const { airportOf, airportsOf, FEW, freshSay, landingAt, leadSay, placesOf, shownOf } = await source('/src/stage/insights/airports.ts') as typeof import('./airports.ts');
const full = () => airportsViews.full().view, tab = (view = full()) => airportsOf(view, infoOf)!;
const row = (code: string, view = full()) => tab(view).airports.rows.find((a) => a.code === code)!;
const statsOf = (code: string, view = full()) => view.airports.airports.find((a) => a.code === code)!;

test('H8.2: the sentences say what is home and what is new, each only with its source', () => {
  assert.deepEqual([leadSay(full()), freshSay(full())], ['Home is XEXA, with 8 of 20 landings.', 'XTWA is new.']);
  const later = full();
  later.today = '2026-02-04';
  assert.equal(freshSay(later), null, '31 days after the first landing nothing is new');
  later.today = '2026-02-03';
  assert.equal(freshSay(later), 'XTWA is new.');
  const two = full();
  statsOf('XTWB', two).firstVisit = '2026-01-04';
  assert.match(freshSay(two)!, /^XT\w+ and XT\w+ are new\.$/);
  const nowhere = full();
  nowhere.airports.home = null;
  assert.equal(leadSay(nowhere), null);
  assert.equal(leadSay(airportsViews['one flight']().view), 'Home is XEXA.', 'home without a landing has no count');
  assert.deepEqual([leadSay(airportsViews.imported().view), freshSay(airportsViews.imported().view)], [null, null]);
});

test('E12.1: the newest places need a recorded landing, home stands last, and the count is of recorded flights', () => {
  assert.deepEqual(tab().places, { sub: '7 airports in 4 countries.', rows: [{ code: 'XTWA', text: 'Trialby, first on 4 Jan' }, { code: 'XTWB', text: 'Placeholder, first on 18 Oct 2025' }, { code: 'XEXD', text: 'Demo Bay, first on 30 Aug 2025' }, { code: 'XEXA', text: 'Home, 8 landings' }] });
  const book = (airports: ReturnType<typeof airport>[], home: string | null = null) => { const view = full(); view.airports = { ...view.airports, airports, home }; return placesOf(view, infoOf); };
  assert.deepEqual(book([airport('XEXA', 2), airport('XEXB', 0, { imported: 3 }), airport('XEXC', 0, { flights: 1 })], 'XEXA').rows, [{ code: 'XEXA', text: 'Home, 2 landings' }]);
  // A place nobody knows the name of, and the country of which nobody knows.
  assert.deepEqual(book([airport('XEXF', 1)]), { sub: '1 airport.', rows: [{ code: 'XEXF', text: 'First on 27 Dec 2025' }] });
  assert.deepEqual([tab(airportsViews.imported().view).places, book([airport('XEXB', 0, { imported: 3 })]).rows], [null, []]);
});

test('H8.2: the count is of recorded flights alone, and the countries go where one is not known', () => {
  assert.deepEqual(tab().top, { title: '7 airports, 7 routes', say: 'Home is XEXA, with 8 of 20 landings.', note: 'XTWA is new. 2 more airports only filed, imported from VATSIM.' });
  assert.equal(tab(airportsViews['a place not known']().view).top.title, '3 airports, 3 routes');
  assert.deepEqual(tab(airportsViews.imported().view).top, { title: 'Where you have filed', say: 'No recorded visit yet.', note: '5 airports only filed, imported from VATSIM.' });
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
  assert.deepEqual([row('XEXA').visits, row('XEXA').filed], ['8 landings', '3 sessions filed, imported from VATSIM']);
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
    assert.deepEqual(globe.routes.map((r) => [`${r.a} ${r.b}`, r.figure.split(' ')[0]]), (routes?.rows ?? []).map((r) => [r.id, r.cells[0].text]), name);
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
  assert.deepEqual(rows[0], { id: 'XEXA XEXF', name: 'XEXA to XEXF', under: 'Exampleton to XEXF', cells: [{ text: '2' }, { text: '1 h 19 min', strong: true, under: '1 without a value' }, { text: '3 min under plan', under: '1 without a value' }] });
  assert.equal(rows[1].name, 'XEXA, local');
  assert.deepEqual(rows[2].cells.slice(1), [{ text: 'Not recorded', quiet: true }, { text: 'no plan to compare', quiet: true }]);
  assert.equal(tab(airportsViews.imported().view).routes, null);
});

test('what is said under the globe', () => {
  assert.equal(row('XEXA').said, 'XEXA, home: 8 landings, 8 flights with XEXB, 4 flights with XEXC, 2 flights with XEXE, 1 flight with XTWA.');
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
  assert.deepEqual([page.title, page.name, page.visits, page.filed], ['XEXA, 8 landings', 'Exampleton', 'First on 2 Apr 2025, last on 21 Dec 2025.', '3 sessions filed, imported from VATSIM']);
  assert.deepEqual(page.figures.map((f) => [f.label, f.figure, f.unit, f.note]), [
    ['Median landing', '1.27', 'G, good', '174 ft/min, the median of 8 landings'], ['Stable by 1,000 ft', '7 of 8', undefined, 'approaches here'],
    ['Taxi in, median', '6', 'min', '10 min out, in: 1 without a value'], ['Runways', '5 on 24, 3 on 06', undefined, undefined], ['Most wind across', '15', 'kt', 'on 9 May 2025'],
  ]);
  assert.equal(page.taxi.sub, 'Median 6 min in, 10 min out; in: 1 without a value.');
  const [into, out] = page.taxi.ways!.map((w) => w.chart!);
  assert.deepEqual(into.ticks, out.ticks);
  assert.deepEqual(into.columns.map((c) => c.figure).slice(2, 4), ['8 min', 'Not recorded']);
  assert.equal(into.columns[3].value, null);
  assert.equal(airportOf(full(), 'XNON', infoOf), null);
  assert.equal(airportOf(full(), undefined, infoOf), null);
});

test('E12, risk 1: an airport whose runways nobody knows has no part for them, and no empty one', () => {
  const page = airportOf(full(), 'XEXE', infoOf)!;
  assert.deepEqual([page.runway, page.figures.map((f) => f.id)], [null, ['g', 'stable', 'taxi']]);
  assert.deepEqual(page.landings!.map((r) => r.cells.slice(0, 2).map((c) => c.text)), [['not known', 'not known']]);
  assert.equal(airportOf(airportsViews['one flight']().view, 'XEXA', infoOf)!.landings, null, 'nobody landed there');
});

test('E12: the last landings stand on the runway with their places, and one the core has no place of is counted apart', () => {
  const view = full(), { sub, chart, note } = airportOf(view, 'XEXA', infoOf)!.runway!, newest = view.logbook.find((r) => r.to === 'XEXA')!, point = view.measures.indexOf('point');
  assert.deepEqual([sub, note], ['Your last 8 landings here, each in its own landing direction.', null]);
  assert.deepEqual(chart!.landings.map((l) => [l.past, l.side]), view.logbook.filter((r) => r.to === 'XEXA').reverse().map((r) => [r.measures[point], r.side]));
  assert.equal(chart!.landings.at(-1)!.name, '21 Dec 2025, XEXB to XEXA, runway 24');
  assert.match(chart!.landings.at(-1)!.place, /^about [\d,]+ ft past the threshold, (\d+ ft (left|right)|on the centreline)$/);
  Object.assign(newest, { side: null, exact: null, measures: newest.measures.map(() => null) });
  const said = () => airportOf(view, 'XEXA', infoOf)!.runway!.sub, short = airportOf(view, 'XEXA', infoOf)!.runway!;
  assert.equal(short.sub, '7 of your last 8 landings here, each in its own landing direction. 1 has no place on the runway.');
  newest.runwayToCome = true;
  assert.equal(said(), '7 of your last 8 landings here, each in its own landing direction. 1 is not worked out yet.');
  // One without a runway is newer than those that are drawn.
  newest.runway = null;
  assert.equal(said(), 'Your last 7 landings here with a known runway, each in its own landing direction.');
  assert.deepEqual(airportOf(view, 'XEXA', infoOf)!.landings![0].cells[0].text, 'not worked out yet');
  assert.equal(short.chart!.landings.at(-1)!.place, 'not known');
});

test("E12: scenery that doesn't fit is said, with no centreline; still to come says nothing of it", () => {
  const view = full(), note = "The scenery of runway 33 doesn't fit wayPoint's data, so nothing is said of the centreline there.", ends = statsOf('XEXC', view).runways!.runways;
  assert.equal(ends[0].runway, BESIDE);
  // Also where a landing would have a side of its own.
  view.logbook.forEach((r) => { if (r.runway === BESIDE) r.side = 20; });
  const there = airportOf(view, 'XEXC', infoOf)!.runway!;
  assert.deepEqual([there.note, there.sub], [note, 'Your last 3 landings here, each in its own landing direction.']);
  // The distance from the threshold stays.
  for (const l of there.chart!.landings) { assert.ok(l.past !== null && l.side === null); assert.match(l.place, /^about [\d,]+ ft past the threshold$/); }
  for (const value of [false, null]) { ends[0].sceneryBeside = value; const page = airportOf(view, 'XEXC', infoOf)!.runway!; assert.deepEqual([page.note, page.chart!.landings.length], [null, 3]); }
});

test('risk 2: the winds at an airport go each by its own runway, and one without a runway or a wind is left out and counted', () => {
  const view = full(), here = view.logbook.filter((r) => r.to === 'XEXA'), rose = () => airportOf(view, 'XEXA', infoOf)!.rose;
  // One wind, 20 kt from 240 degrees, met on both runways: from ahead on 24, from behind on 06.
  for (const r of here) Object.assign(r, { windLeft: 0, windAhead: r.runway === '24' ? 20 : -20 });
  assert.deepEqual([...new Set(rose()!.chart.landings.map((l) => `${l.name.slice(-9)} ${l.wind.along} ${l.text}`))].sort(), ['runway 06 20 20 kt behind', 'runway 24 -20 20 kt ahead']);
  assert.equal(rose()!.sub, 'The wind of your last 8 landings here.');
  Object.assign(here[0], { runway: null, windLeft: null, windAhead: null });
  here[1].windAhead = null;
  Object.assign(here[2], { runway: null, runwayToCome: true });
  assert.deepEqual([rose()!.chart.landings.length, rose()!.sub], [5, 'The wind of 5 of your last 8 landings here. 1 is not worked out yet. The runway or the wind of 2 is not known.']);
  // One whose runway is known, its place and its wind not yet: the runway says so, and the winds not again.
  Object.assign(here[2], { runway: '24', windLeft: null, windAhead: null, measures: here[2].measures.map(() => null) });
  const { runway, rose: winds } = airportOf(view, 'XEXA', infoOf)!;
  assert.match(runway!.sub!, /\. 1 is not worked out yet\./);
  assert.equal(winds!.sub, 'The wind of 5 of your last 8 landings here. The runway or the wind of 2 is not known.');
  here.slice(1).forEach((r) => { r.runway = null; });
  assert.equal(rose(), null);
});

test('E12: while flights are still being worked out nothing is called not recorded', () => {
  const view = stillToCome(), page = airportOf(view, 'XEXA', infoOf)!;
  assert.deepEqual(page.figures.map((f) => [f.id, f.sign]), [['g', 'Not worked out yet'], ['stable', 'Not worked out yet'], ['taxi', undefined], ['runways', 'Not worked out yet'], ['across', 'Not worked out yet']]);
  assert.equal(page.runway, null);
  assert.doesNotMatch(JSON.stringify([page.figures, page.landings, tab(view).airports.rows]), /ot recorded|ot judged/);
});

test('E12: landings that were all calm have 0 kt as the most, and a wind nobody told is not one', () => {
  const view = full(), a = statsOf('XEXA', view), across = () => airportOf(view, 'XEXA', infoOf)!.figures.find((f) => f.id === 'across');
  a.across = { flight: null, counted: 6, of: 8, asMuch: 0, waits: false };
  assert.deepEqual(across(), { id: 'across', label: 'Most wind across', figure: '0', unit: 'kt', note: '2 landings without it' });
  a.across.counted = 0;
  assert.equal(across(), undefined);
});

test('a diverted flight is a landing at the airport it came down at, with its G and on its page', () => {
  const view = full(), [last] = view.logbook;
  Object.assign(last, { to: null, landedAt: 'XTWA' });
  const { landings, runway } = airportOf(view, 'XTWA', infoOf)!;
  assert.deepEqual([landings!.map((r) => r.id), runway!.chart!.landings.map((l) => l.id)], [[last.id], [last.id]]);
  assert.match(runway!.chart!.landings[0].name, /XEXA to XTWA/);
});

test('one airport with little: no landing yet, one visit, and a way that was never recorded', () => {
  const left = airportOf(airportsViews['one flight']().view, 'XEXA', infoOf)!;
  assert.deepEqual(left.figures.map((f) => f.sign), ['No landing yet', 'No landing yet', 'No landing yet']);
  assert.deepEqual([left.title, left.visits, left.figures[2].note], ['XEXA', '1 flight from here, no landing yet.', '11 min out']);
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
  for (const { measure } of [airports.how, one.how]) assert.match(measure.method, /A landing counts at the airport you landed at, also where the plan went to another\..*G is the highest the sim reported.*hard from/);
  assert.match(one.how.measure.method, /judged at 1,000 ft above your touchdown point\. Taxi in is landing to on blocks\. Taxi out is off blocks to take-off\./);
  assert.match(routes!.how.measure.method, /^Flights per pair of airports in both directions, and the median block time against the plan's\./);
  assert.doesNotMatch(airportOf(airportsViews['one flight']().view, 'XEXA', infoOf)!.how.measure.method, /hard from/, 'nobody landed there');
});

test('nothing at all: no flight and no import', () => { assert.equal(airportsOf(airportsViews.none().view, infoOf), null); });
