// How you touch down, where on the runway, with the wind across and at night (E6): the four pages under their answer.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, close, document, source, window, type Page } from '../../testing/dom.ts';
import { openLanding } from '../../testing/landingPages.ts';
import { flightCalls, flightViews } from '../../testing/flightViews.ts';
import { drawnFor } from '../../testing/landingScene.ts';
import { bookOf, landingCases, landingPage, runwayPage, type LandingCase, type LandingId } from '../../testing/landingViews.ts';
import { settle } from '../../testing/logbook.ts';
import { answered } from '../../testing/answerViews.ts';
import { askedOf } from '../../testing/choiceViews.ts';
import type { LandingPage, RunwayPage } from '../../state.ts';

after(close);
const { answerSay, pageOf } = await source('/src/stage/insights/answers.ts') as typeof import('../../stage/insights/answers.ts');
const { landingDrawn } = await source('/src/stage/insights/landing.ts') as typeof import('../../stage/insights/landing.ts');
const { runwayDrawn } = await source('/src/stage/insights/runway.ts') as typeof import('../../stage/insights/runway.ts');
const names = Object.keys(landingCases) as (keyof typeof landingCases)[], of = (id: LandingId) => names.map((n) => [n, landingCases[n]()] as [string, LandingCase]).filter(([, c]) => c.id === id);
/** What a landing says of itself, wherever it is chosen. */
function pointsOf(one: LandingCase): { id: string; said: string }[] {
  const { chart, only } = drawnFor(one);
  if (!chart) return only ? [only] : [];
  return chart.kind === 'trend' ? chart.line.points.map((p) => ({ id: p.id, said: p.said })) : chart.kind === 'field' ? chart.line.points.map((p) => ({ id: p.id, said: `${p.name}: ${p.place}, ${p.figure}.` })) : chart.line.landings.map((l) => ({ id: l.id, said: `${l.name}: ${l.place}, ${l.figure}.` }));
}

test('risk 1: "about" stands in every sentence with a place that was worked out, and in none with the sim\'s own', () => {
  let about = 0, own = 0;
  for (const [name, one] of (['runway', 'wind', 'night'] as const).flatMap(of)) {
    const places = new Map((one.given.page as { landings: { id: string; exact: boolean | null; side: number | null; point?: number | null }[] }).landings.map((l) => [l.id, l]));
    for (const { id, said } of pointsOf(one)) {
      const { exact, side, point } = places.get(id)!, told = (one.id === 'runway' && point !== null) || !!side;
      assert.equal(/\babout \d/.test(said), told && exact === false, `${name}: ${said}`);
      if (told) { if (exact) own++; else about++; }
    }
    // The figures of the newest one, and the middle of many places.
    const { figures, groups } = drawnFor(one), newest = [...places.values()].at(-1)!;
    for (const f of figures.filter((x) => ['last', 'side'].includes(x.id) && x.figure)) assert.equal(f.figure!.startsWith('About '), newest.exact === false, `${name}: ${f.label}`);
    for (const row of groups?.table.rows ?? []) assert.match(row.cells[1].text, /^(About|Under) \d+ ft$|^too few to say$/);
  }
  assert.ok(about > 100 && own > 5, `${about} and ${own}`);
});

const chartOf = (page: Page): HTMLElement => page.find('[data-press="ins.landing.pick"]'), said = (page: Page) => page.text('.wl-chart__say').replace(/\s+/g, ' ');
const until = async (there: () => boolean) => { for (const end = Date.now() + 20_000; Date.now() < end && !there();) await settle(); for (let i = 0; i < 4; i++) await settle(); };
const openFlight = () => new URLSearchParams(window.location.search).get('flight');
const key = (page: Page, name: string, on = chartOf(page)) => act(() => { on.dispatchEvent(new window.KeyboardEvent('keydown', { key: name, bubbles: true, cancelable: true })); });
test('risk 2: of 300 landings the newest is named first, and each is reached by the arrow keys', async () => {
  const view = bookOf(300), base = landingCases.touchdown(), one: LandingCase = { ...base, insights: { ...base.insights, logbook: view.logbook }, given: { ...base.given, page: landingPage(view) } as LandingCase['given'] };
  const { page, end } = await openLanding(one, flightCalls(flightViews.last())), rows = [...view.logbook], seen = new Set<string>();
  assert.equal(said(page), '10 Jan, XEXB to XEXA: 1.24 G, good, 168 ft/min, 9 kt across.');
  for (const row of rows) { assert.ok(said(page).includes(`${row.from} to ${row.to}: ${row.g!.toFixed(2)} G`), row.id); seen.add(chartOf(page).getAttribute('aria-valuenow')!); key(page, 'ArrowLeft'); }
  assert.equal(seen.size, 300);
  key(page, 'End');
  key(page, 'ArrowLeft');
  page.click(page.find('[data-press="ins.landing.open"]'));
  await until(() => page.all('#flight').length === 1);
  assert.equal(openFlight(), rows[1].id);
  // Enter on the drawing opens it too, and the way back finds the drawing.
  page.click(page.find('[data-press="fl.back"]'));
  await until(() => page.all('.wl-page-insights__landings').length === 1);
  chartOf(page).focus();
  key(page, 'Enter');
  await until(() => page.all('#flight').length === 1);
  page.click(page.find('[data-press="fl.back"]'));
  await until(() => page.all('.wl-page-insights__landings').length === 1);
  assert.ok(document.activeElement === chartOf(page), document.activeElement?.outerHTML.slice(0, 80));
  assert.ok(said(page).includes('G'));
  end();
});

test('softer is not better: no landing leads, no word praises, and "changed" is only what the core says', () => {
  for (const name of names) {
    const one = landingCases[name](), { figures, changed, says, title, sub, notes, groups } = drawnFor(one), all = JSON.stringify([figures, changed, says, title, sub, notes, groups, pointsOf(one)]);
    assert.doesNotMatch(all, /softest|hardest|best|worst|better(?!:)|other pilots|percent|record\b/i, name);
    assert.match(JSON.stringify(pageOf(one.id, one.insights).how), /other pilots/, 'how it is measured says it');
    assert.equal(says.includes('Softer is not better: a long flare costs runway.'), one.id === 'landing');
    assert.equal(changed.length > 0, name === 'touchdown', name);
  }
  assert.deepEqual(drawnFor(landingCases.touchdown()).changed, ['17 of your last 20 landings were lower in G than 30 of the 40 before them, since 2 Dec 2025.']);
});

test('few landings stand alone: no range and no counts under five, the first ten beside the last ten from sixty, the aim only when it is set, and the only one has its words and its press', async () => {
  const idsFor = (n: number) => { const view = bookOf(n), base = landingCases.touchdown(), { figures, notes } = drawnFor({ ...base, insights: { ...base.insights, logbook: view.logbook }, given: { ...base.given, page: landingPage(view) } as LandingCase['given'] }); return [figures.map((f) => f.id).join(), notes.length]; };
  assert.deepEqual([idsFor(4), idsFor(5), idsFor(59), idsFor(60)], [['last', 0], ['last,range', 1], ['last,usual,range', 1], ['last,usual,range,tens', 1]]);
  const odd = drawnFor(landingCases['touchdown odd']()).figures, figure = (id: string) => odd.find((f) => f.id === id);
  assert.deepEqual([odd[0].label, figure('aim')?.figure], ['On 7 Jan', 'up to 1.50']);
  assert.match(figure('aim')!.under!, /^in your aim: 1\.\d\d G, last 10$/);
  assert.match(figure('usual')!.under!, /of the 20 before 10 Jan, XEXB to XEXA$/, 'not before the landing beside it');
  assert.match(drawnFor(landingCases.runway()).figures.at(-1)!.under!, /^\d+ under 5 ft, of 20 with a centreline$/);
  const range = (at: 'all' | '20') => { const { insights, given } = landingCases.touchdown(); return landingDrawn(given.page as LandingPage, insights, askedOf('landing', 'XTWN', 179, at, 'wind', [])).figures.find((f) => f.id === 'range')!.label; };
  assert.deepEqual([range('all'), range('20')], ['All of them', 'Lowest and highest']);
  const lines = (at: 'all' | '20') => { const { insights, given } = landingCases.runway(); return runwayDrawn(given.page as RunwayPage, insights, askedOf('runway', 'XTWN', 20, at, 'wind', [])).sub!; };
  assert.match(lines('all'), /^(All \d+|\d+ of all \d+) landings on this type,/);
  assert.match(lines('20'), /^(Your last 20|\d+ of your last 20) landings on this type,/);
  // Not every landing of the type has its place.
  const long = bookOf(179), { landings } = runwayPage(long), placed = Array.from({ length: 150 }, (_, i) => ({ ...landings[i % landings.length], id: `p${i}` }));
  assert.equal(runwayDrawn({ ...runwayPage(long), landings: placed }, answered(long), askedOf('runway', 'XTWN', 179, 'all', 'wind', [])).sub, '150 of all 179 landings on this type, each in its own landing direction.');
  const { insights } = landingCases['touchdown odd'](), none = { ...insights.answers.answers.find((a) => a.id === 'landing')!, state: 'cantTell', reason: 'notRecorded', values: null } as Parameters<typeof answerSay>[0];
  assert.equal(answerSay(none, insights), "Can't tell. Your last flight has no reading of it. 2 landings on this type have a landing rate.");
  const { page, end } = await openLanding(landingCases['runway one'](), flightCalls(flightViews.last()));
  assert.match(page.text('[data-v="ins.landing.drawing"]'), /10 Jan, XEXB to XEXA, runway 24: about 2,100 ft past the threshold, 10 ft right, 1\.24 G/);
  assert.equal(page.all('[role="tabpanel"] :is([data-tone="caution"], [data-tone="failed"])').length, 0);
  page.click(page.find('[data-press="ins.landing.open"]'));
  await until(() => page.all('#flight').length === 1);
  assert.equal(openFlight(), landingCases['runway one']().insights.logbook[0].id);
  end();
});

test('two drawings of the same landings have one way on to one flight, and each its own where two are chosen', async () => {
  const one = landingCases.wind(), { page, end } = await openLanding(one, flightCalls(flightViews.last())), ways = () => page.all('[data-press="ins.landing.open"]').map((e) => e.closest('[data-v]')!.getAttribute('data-v'));
  assert.deepEqual(ways(), ['ins.landing.winds']);
  key(page, 'ArrowLeft');
  assert.deepEqual(ways(), ['ins.landing.winds', 'ins.landing.drawing']);
  page.click(page.find('[data-v="ins.landing.drawing"] [data-press="ins.landing.open"]'));
  await until(() => page.all('#flight').length === 1);
  assert.equal(openFlight(), one.insights.logbook[1].id);
  end();
  const again = await openLanding(landingCases.wind()), left = () => again.page.all('[data-press="ins.landing.open"]').map((e) => e.closest('[data-v]')!.getAttribute('data-v'));
  key(again.page, 'ArrowLeft', again.page.find('[data-press="ins.landing.wind"]'));
  assert.deepEqual(left(), ['ins.landing.winds', 'ins.landing.drawing']);
  again.end();
});

test("where the scenery doesn't fit, the landings leave the centreline out and the page says it once", () => {
  for (const name of ['runway odd', 'wind odd', 'night odd'] as const) {
    const one = landingCases[name](), { notes } = drawnFor(one), at = new Set(one.insights.logbook.filter((r) => r.runway === '15').map((r) => r.id));
    const shown = (one.given.page as { landings: { id: string }[] }).landings.filter((l) => at.has(l.id)).length;
    assert.deepEqual(notes, [`The scenery of runway 15 at XEXB doesn't fit wayPoint's data, so nothing is said of the centreline there, at ${shown} landings.`], name);
    for (const { id, said: words } of pointsOf(one).filter((p) => at.has(p.id))) assert.doesNotMatch(words, / ft (left|right|off)|on the centreline/, words);
  }
});
