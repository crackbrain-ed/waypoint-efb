// The page of a flight (E9): it is judged by what was before it, a flight that is gone says so, and the way there and back.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import type { FlightPage } from '../../state.ts';
import { act, close, document, window, type Page } from '../../testing/dom.ts';
import { flightCalls, flightOf, flightViews, recorded, type FlightCase } from '../../testing/flightViews.ts';
import { latest } from '../../testing/homeViews.ts';
import { openLine } from '../../testing/line.ts';
import { openLogbook, settle } from '../../testing/logbook.ts';
import { historyAt } from '../../testing/logbookViews.ts';
import { chooseBeside, openFlight } from '../../testing/openBook.ts';
import { load } from '../../testing/snapshots.ts';

after(close);
let end = () => {};
afterEach(async () => { end(); end = () => {}; await settle(); window.history.replaceState(null, '', '/'); });
const text = (page: Page, of: string) => page.all(`[data-v="${of}"]`).map((e) => e.textContent!.replace(/\s+/g, ' ').trim()).join(' ');
const open = async (one: FlightCase, options = {}) => { const line = await openFlight(one, options); end = line.end; return line.page; };
const press = async (page: Page, name: string, value?: string) => { const button = page.find(`[data-press="${name}"]${value ? `[value="${value}"]` : ''}`); button.focus(); page.click(button); for (let i = 0; i < 6; i++) await settle(); };
const go = async (by: number) => { await act(async () => { window.history.go(by); }); for (let i = 0; i < 8; i++) await settle(); };
const search = () => window.location.search, title = (page: Page) => page.text('#logbook-part h2');
/** Drawn is the page of whichever flight was asked for. */
const anyFlight = () => { const insights = recorded(latest()), d = insights.home.latest!; return { insights, calls: { flightPage: async (id: string): Promise<FlightPage> => flightOf(insights, d, insights.logbook.findIndex((r) => r.id === id)), debrief: async () => structuredClone(d) } }; };

test('risk 1: a later flight changes no word of an old one: with 20 flights in the book and with 300 it reads the same', async () => {
  const one = flightViews.last(), words = async (later: number) => {
    const { insights } = flightViews.last(), row = insights.logbook[0], more = Array.from({ length: later }, (_, i) => ({ ...row, id: `later${i}`, date: '2027-03-04', aircraft: i % 2 ? 'XPRP' : 'XTRI', g: 1.8, word: 'firm' as const }));
    const types = later ? ['XPRP', 'XTRI'].map((key) => ({ ...insights.types[0], key, name: key })) : [];
    const page = await open({ ...one, insights: { ...insights, now: later ? '2027-03-05T10:00:00+00:00' : insights.now, today: later ? '2027-03-05' : insights.today, flights: 20 + later, logbook: [...more, ...insights.logbook], types: [...insights.types, ...types] } });
    page.click(page.find('[data-v="fl.how"] button'));
    const said = [text(page, 'fl.head'), page.text('.wl-page-logbook'), document.querySelector('.wl-popover')!.textContent];
    end();
    return said;
  };
  const alone = await words(0);
  assert.equal(alone[0], '10 Jan 2026, XEXB to XEXA, XTWN');
  assert.deepEqual(await words(280), alone);
});

test('risk 2: a flight that is deleted or of another book says so, with the way back and nothing else to press', async () => {
  const page = await open(flightViews.gone());
  assert.deepEqual([title(page), text(page, 'fl.state') /* drawn, and spoken */], ['Flight', 'wayPoint has no such flight.'.repeat(2)]);
  assert.deepEqual(page.all('#logbook-part [data-press]').map((b) => (b as HTMLElement).dataset.press), ['fl.back']);
  await press(page, 'fl.back');
  for (const by = Date.now() + 20_000; Date.now() < by && !page.all('[data-v="log.rows"]').length;) await settle();
  assert.deepEqual([page.all('[data-v="log.rows"]').length, search()], [1, '?p=logbook&tab=Flights']);
});

test("risk 4: the figure, its line and its mark are of one value, and the place under the runway is that of the drawing", async () => {
  const page = await open(flightViews.last());
  assert.match(text(page, 'fl.lead'), /^6.* min late into the descent$/);
  assert.match(text(page, 'fl.say'), /started down between 4 min early and 5 min late\./);
  assert.deepEqual(page.all('[data-v="fl.usual"] [data-outside]').map((r) => r.querySelector('.wl-usual-strip__name')!.textContent), ['Start of descent', 'Dispatch to off blocks']);
  assert.match(text(page, 'fl.profile'), /6 min late/);
  // From the threshold to the point, on the scale of its own foot: 2,100 of it.
  const chart = page.find('[data-v="fl.runway"] svg'), dot = Number(chart.querySelector('.wl-chart__dot')!.getAttribute('cx')), at = (name: string) => Number([...chart.querySelectorAll('text')].find((t) => t.textContent!.startsWith(name))!.getAttribute('x'));
  assert.ok(Math.abs((dot - at('1,000')) / (at('2,000') - at('1,000')) - 1.1) < 0.02);
  assert.match(text(page, 'fl.runway'), /About 2,100 ft past the threshold, about 10 ft right of the centreline\./);
  assert.match(text(page, 'fl.usual'), /about 2,100 ft/);
  end(); await settle();
  // A wind that is not known keeps its reason.
  const calm = flightViews.last();
  if (typeof calm.page === 'object' && 'place' in calm.page) Object.assign(calm.page.place, { across: null, ahead: null, acrossReason: 'noWind' });
  assert.match(text(await open(calm), 'fl.runway'), /The wind at touchdown is not known\. Too little wind was recorded\./);
  end(); await settle();
  // A plan that has no runway says so.
  const last = flightViews.last();
  if (typeof last.page === 'object' && 'place' in last.page) last.page.place.planned = null;
  assert.match(text(await open(last), 'fl.told'), /not known, landed on 24\s*The plan names no runway\./);
});

test('one part of the score is open, the one that lost most, and a press opens another; one that was not counted says why always', async () => {
  const page = await open(flightViews.older()), opened = () => page.all('[data-press="fl.score.part"][aria-expanded="true"]').map((b) => (b as HTMLButtonElement).value);
  assert.deepEqual(opened(), ['stable']);
  assert.equal(text(page, 'fl.score').match(/Not counted for flights before 1\.0\.16\./g)!.length, 2);
  assert.deepEqual(page.all('[data-press="fl.score.part"]').length, 3);
  await press(page, 'fl.score.part', 'touchdown');
  assert.deepEqual(opened(), ['touchdown']);
  await press(page, 'fl.score.part', 'touchdown');
  assert.deepEqual(opened(), []);
  assert.equal(text(page, 'fl.gaps').split('Before 1.0.14 only the last time away was kept.').length, 2);
  end();
  // A recording that was worked out otherwise: the points stand, and no reason is made up for them.
  const other = flightViews.older(), d = other.debrief!;
  d.gates = d.gates.map((gate) => ({ ...gate, stable: null }));
  d.landing = { ...d.landing!, parts: d.landing!.parts.map((p) => ({ ...p, points: null })) };
  const odd = await open(other);
  assert.match(text(odd, 'fl.score'), /Stable18 of 35/);
  assert.doesNotMatch(text(odd, 'fl.score'), /full marks/);
});

test('a flight that can not be read says so and is read again by its press', async () => {
  const one = flightViews.last(), { flightPage } = flightCalls(one);
  let refuse = true;
  const page = await open(one, { flightPage: () => (refuse ? Promise.reject(new Error('No answer.')) : flightPage()) });
  assert.match(text(page, 'fl.state'), /This flight can't be read now\. ?No answer\. ?Try again$/);
  refuse = false;
  await press(page, 'fl.again');
  assert.equal(page.all('#flight-told').length, 1);
});

test('from Insights to its flight, to the one before it and back: height, focus and the part that was pressed, also after a reload', async () => {
  for (const [here, reloads] of [['pc', false], ['device', true]] as const) {
    const { insights, calls } = anyFlight(), given = { ...calls, lock: { here } }, line = await openLogbook({ told: load('start-recent'), insights, history: historyAt() }, 'Insights', given);
    end = line.end;
    let page = line.page;
    await press(page, 'ins.last.part', 'air');
    page.find('main').scrollTop = 140;
    await press(page, 'ins.last.flight');
    assert.deepEqual([search(), title(page), page.find('main').scrollTop], ['?p=logbook&tab=Flights&flight=f0', '10 Jan 2026, XEXB to XEXA, XTWN', 0]);
    assert.ok(document.activeElement === page.find('#flight'));
    assert.equal(page.text('[data-press="fl.back"]'), 'Insights');
    const steps = window.history.length;
    await press(page, 'fl.before');
    // In its place: the way back is one step still, and leads where it led.
    assert.deepEqual([search(), title(page), page.text('[data-press="fl.back"]'), window.history.length], ['?p=logbook&tab=Flights&flight=f1', '2 Jan 2026, XEXA to XEXC, XTWN', 'Insights', steps]);
    assert.ok(document.activeElement === page.find('#flight'));
    if (reloads) {
      end();
      const again = await openLine(load('start-recent'), { ...given, insights: async () => structuredClone(insights), history: async () => historyAt() });
      ({ page, end } = again);
      for (let i = 0; i < 8; i++) await settle();
      assert.equal(title(page), '2 Jan 2026, XEXA to XEXC, XTWN');
    }
    await go(-1);
    for (const by = Date.now() + 20_000; Date.now() < by && !page.all('#last-flight').length;) await settle();
    assert.deepEqual([page.find('main').scrollTop, page.find('[data-press="ins.last.part"][aria-pressed="true"]').textContent!.startsWith('Air time')], [140, true]);
    assert.ok(document.activeElement === page.find('[data-press="ins.last.flight"]'), here);
    end();
  }
});

test('the first of the choice stands beside a flight, read once that is drawn, says when it can not be, and the way back from it leads to the place it was opened from', async () => {
  const { insights, calls } = anyFlight(), asked: string[] = [], drawn: boolean[] = [];
  let refuse = true;
  const flightPage = (id: string) => { asked.push(id); drawn.push(!!document.querySelector('#beside')); return id === 'f6' && refuse ? Promise.reject(new Error('No answer.')) : calls.flightPage(id); };
  const page = await open({ ...flightViews.last(), insights }, { ...calls, flightPage }), box = () => page.text('.wl-select-box[data-press="fl.beside.pick"] .wl-select-box__value');
  assert.deepEqual([asked, drawn, box(), page.all('[data-press="fl.after"]').length], [['f0', 'f6'], [false, true], '13 Dec 2025, XEXB to XEXA', 0]);
  assert.match(text(page, 'fl.beside'), /The other flight can't be read now. ?No answer. ?Try again ?Open the other flight$/);
  refuse = false;
  await press(page, 'fl.beside.again');
  assert.deepEqual([asked, page.all('[data-v="fl.beside"] tbody th[scope="row"]').length > 7], [['f0', 'f6', 'f6'], true]);
  await chooseBeside(page, 'f8');
  assert.equal(asked.at(-1), 'f8');
  page.find('main').scrollTop = 700;
  await press(page, 'fl.beside.open');
  assert.deepEqual([title(page), page.text('[data-press="fl.back"]'), box()], ['6 Dec 2025, XEXB to XEXA, XTWN', '10 Jan 2026', '10 Jan 2026, XEXB to XEXA']);
  await press(page, 'fl.back');
  for (let i = 0; i < 6; i++) await settle();
  assert.deepEqual([title(page), box(), page.find('main').scrollTop], ['10 Jan 2026, XEXB to XEXA, XTWN', '6 Dec 2025, XEXB to XEXA', 700]);
  assert.ok(document.activeElement === page.find('[data-press="fl.beside.open"]'));
  // The third one before could have the same flight beside it, and still begins with its own first.
  for (let i = 0; i < 3; i++) await press(page, 'fl.before');
  assert.deepEqual([title(page), box(), asked.slice(-2)], ['20 Dec 2025, XEXD to XEXA, XTWN', '10 Jan 2026, XEXB to XEXA', ['f3', 'f0']]);
  end(); await settle();
  const alone = flightViews.last();
  (alone.page as FlightPage).beside = { sameRoute: [], sameLanding: [] };
  assert.equal((await open(alone)).all('[data-v="fl.beside"]').length, 0);
});

test('after its debrief the page stands as it was left', async () => {
  const page = await open(flightViews.last());
  page.find('main').scrollTop = 90;
  await press(page, 'fl.open');
  page.click(page.button('Back'));
  for (let i = 0; i < 8; i++) await settle();
  assert.equal(page.find('main').scrollTop, 90);
  assert.ok(document.activeElement === page.find('[data-press="fl.open"]'));
});
