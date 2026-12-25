import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, close, render, type Options, type Page } from './testing/dom.ts';
import { load, loadDebrief, loadInsights } from './testing/snapshots.ts';
import { CoreError } from './answer.ts';
import type { Coaching, Figure, Insights, Piece } from './state.ts';
import { blockText, dayText } from './insights.ts';

after(close);

const settle = () => act(async () => {});
const link = (page: Page, words: string, among = '.wp-nav-rail__item, .wp-tab') => {
  const found = page.all(among).find((a) => a.textContent!.trim() === words);
  if (!found) throw new Error(`no link "${words}"`);
  return found;
};

/** The Logbook from the rail, on its Insights tab. */
function toInsights(page: Page) {
  page.click(link(page, 'Logbook', '.wp-nav-rail__item'));
  page.click(link(page, 'Insights', '.wp-tab'));
}

/** The Start page with the rail used to open `words`, the view answering at once. */
async function open(words: 'Insights' | 'Logbook', view: Insights = loadInsights('full'), options: Options = {}) {
  const snapshot = load('start-recent');
  const debrief = loadDebrief('example');
  const page = render(snapshot, { insights: async () => structuredClone(view), debrief: async () => debrief, ...options });
  if (words === 'Insights') toInsights(page);
  else page.click(link(page, words));
  await settle();
  return { page, snapshot };
}
const heading = (page: Page) => page.text('main h1');

test('the rail opens Insights and the Logbook, and the tabs go between their pages', async () => {
  const { page } = await open('Insights');
  assert.equal(heading(page), 'Insights');
  assert.equal(link(page, 'Insights').getAttribute('aria-current'), 'page');
  for (const [tab, title] of [['You', 'You'], ['Aircraft', 'Aircraft'], ['Airports', 'Airports and routes'], ['Evenings', 'Your evenings'], ['Flights', 'Logbook']]) {
    page.click(link(page, tab, '.wp-tab'));
    assert.equal(heading(page), title);
  }
  assert.equal(link(page, 'Flights').getAttribute('aria-current'), 'page');
  page.click(link(page, 'Insights'));
  assert.equal(heading(page), 'Insights');
  page.unmount();
});

test('a type and an airport have a way back to their list', async () => {
  const { page } = await open('Insights');
  page.click(link(page, 'Aircraft', '.wp-tab'));
  page.click(page.all('.wp-type-card[href]')[0]);
  assert.equal(heading(page), loadInsights('full').types[0].name);
  page.click('.wp-page__crumb a');
  assert.equal(heading(page), 'Aircraft');
  page.click(link(page, 'Airports', '.wp-tab'));
  page.click(page.all('a.wp-list-row')[0]);
  assert.equal(heading(page), loadInsights('full').airports.airports[0].code);
  page.click('.wp-page__crumb a');
  assert.equal(heading(page), 'Airports and routes');
  page.unmount();
});

test('a logbook row opens its debrief, and Done comes back to the logbook', async () => {
  const view = loadInsights('full');
  const { page } = await open('Logbook');
  assert.equal(page.all('.wp-logbook__row').length, view.logbook.length);
  page.click(page.all('.wp-logbook__row')[0]);
  await settle();
  assert.deepEqual(page.asked, [view.logbook[0].id]);
  assert.equal(heading(page), 'Debrief');
  page.click(page.button('Done'));
  await settle();
  assert.equal(heading(page), 'Logbook');
  page.unmount();
});

test('Home from a debrief over the logbook leaves both, and the next Logbook starts at the list', async () => {
  const { page } = await open('Logbook');
  page.click(page.all('.wp-logbook__row')[0]);
  await settle();
  page.click(link(page, 'Fly'));
  assert.ok(page.app.querySelector('.wp-start'), 'Start');
  page.click(link(page, 'Logbook'));
  await settle();
  assert.equal(heading(page), 'Logbook');
  page.unmount();
});

test('a debrief from Start does not show under Logbook', async () => {
  const snapshot = load('start-recent');
  const page = render(snapshot, { insights: async () => loadInsights('full'), debrief: async () => loadDebrief('example') });
  page.click(page.all('button.fx-recent__item')[0]);
  await settle();
  assert.equal(heading(page), 'Debrief');
  page.click(link(page, 'Logbook'));
  await settle();
  assert.equal(heading(page), 'Logbook');
  page.unmount();
});

test('a flight starting under Insights leaves it open, and Flight leads back', async () => {
  const { page } = await open('Insights');
  page.update(load('climb'));
  assert.equal(heading(page), 'Insights');
  page.click(link(page, 'Fly'));
  assert.equal(page.app.querySelector('.wp-tabs'), null);
  page.click(link(page, 'Logbook'));
  await settle();
  page.click(page.all('.wp-logbook__row')[0]);
  await settle();
  assert.equal(heading(page), 'Debrief', 'opened during a flight');
  page.click(link(page, 'Fly'));
  assert.equal(page.app.querySelector('.wp-debrief-head'), null);
  page.unmount();
});

test('the view is read again when another flight is the newest, also from none', async () => {
  let reads = 0;
  const snapshot = load('start-recent');
  snapshot.recent = null;
  const page = render(snapshot, { insights: async () => { reads++; return loadInsights('full'); } });
  toInsights(page);
  await settle();
  assert.equal(reads, 1);
  page.update(structuredClone(snapshot));
  await settle();
  assert.equal(reads, 1);
  page.update(load('start-recent'));
  await settle();
  assert.equal(reads, 2);
  page.unmount();
});

test('it says it is reading, a late answer is dropped, and a read that fails says why', async () => {
  let answer!: (view: Insights) => void;
  const page = render(load('start-recent'), { insights: () => new Promise<Insights>((done) => { answer = done; }) });
  toInsights(page);
  assert.match(page.text('main'), /Reading your logbook…/);
  page.click(link(page, 'Fly'));
  await act(async () => answer(loadInsights('full')));
  assert.ok(page.app.querySelector('.wp-start'));
  page.unmount();

  let broken = true;
  const refused = render(load('start-recent'), { insights: async () => { if (!broken) return loadInsights('full'); throw new CoreError("wayPoint can't read the flight file.", 503, 'store-unavailable'); } });
  toInsights(refused);
  await settle();
  assert.match(refused.text('main'), /Couldn't read your flights\..*can't read the flight file/);
  assert.doesNotMatch(refused.text('main'), /Reading/);
  broken = false;
  refused.click(refused.button('Try again'));
  assert.match(refused.text('main'), /Reading your logbook…/);
  await settle();
  assert.match(refused.text('main'), /Your last 20 flights/);
  refused.unmount();
});

test('no flights: one button to Start, and no chart of nothing', async () => {
  const { page } = await open('Insights', loadInsights('none'));
  assert.match(page.text('main'), /No flights yet/);
  page.click(page.button('No flights yet. Start one.'));
  assert.ok(page.app.querySelector('.wp-start'));
  page.unmount();
});

test('four flights show what can be shown, and compare nothing', async () => {
  const { page } = await open('Insights', loadInsights('four'));
  assert.match(page.text('main'), /Goals after 20 flights/);
  assert.equal(page.all('.ix-col[title]').length, 4);
  assert.equal(page.app.querySelector('.ix-tape__then'), null);
  page.click(link(page, 'You', '.wp-tab'));
  assert.match(page.text('main'), /Trends after 5 flights\. You have 4\./);
  page.unmount();
});

const full = loadInsights('full');
const coaching = (over: Partial<Coaching>): Coaching => ({ ...full.coaching, ...over });

test('a goal is saved with the version the page showed, and the answer is shown', async () => {
  const saved = coaching({ version: 'v2', goals: [{ id: 'pushback', chosen: true, from: null, to: null, last: [true, false], met: 1, unjudged: 0, try: null }] });
  const { page } = await open('Insights', full, { saveGoals: async () => saved });
  page.click(page.button('Change'));
  page.click('#goal-first');
  page.click(page.all('[role="option"]').find((o) => o.textContent === 'Pushback within 45 min of Start')!);
  page.click(page.button('Save'));
  await settle();
  assert.deepEqual(page.coached, [['goals', [{ id: 'pushback', from: null, to: null }], full.coaching.version]]);
  assert.match(page.text('.wp-goal'), /Pushback within 45 min of Start.*1 of your last 2/);
  page.unmount();
});

test('a refused save says why, reads again, and a second press waits for the first', async () => {
  let reads = 0;
  let refuse!: (error: Error) => void;
  const page = render(load('start-recent'), {
    insights: async () => { reads++; return loadInsights('full'); },
    saveGoals: () => new Promise<Coaching>((_, no) => { refuse = no; }),
  });
  toInsights(page);
  await settle();
  page.click(page.button('Change'));
  page.click(page.button("Use wayPoint's pick"));
  assert.equal((page.button('Change') as HTMLButtonElement).disabled, true);
  assert.equal(page.coached.length, 1);
  await act(async () => refuse(new CoreError('The goals were changed on another screen.', 409, 'coaching-changed')));
  assert.match(page.text('.wp-app__banner'), /changed on another screen/);
  assert.equal(reads, 2);
  page.unmount();
});

test('a muted topic is listed and can be turned back on', async () => {
  const view = structuredClone(full);
  view.coaching.muted = [{ topic: 'slowEarlier', until: null }];
  const { page } = await open('Insights', view, { unmute: async () => coaching({ muted: [] }) });
  assert.match(page.text('main'), /For good\s*Approach speed notes/);
  page.click(page.button('Turn on'));
  await settle();
  assert.deepEqual(page.coached, [['unmute', 'slowEarlier']]);
  assert.doesNotMatch(page.text('main'), /Muted notes/);
  page.unmount();
});

test('muting on the debrief reads it again and says so; a refusal keeps the note', async () => {
  const debrief = loadDebrief('scored');
  debrief.notes = [{ kind: 'try', topic: 'slowEarlier', values: {}, history: null, count: null, ofLast: null }];
  let reads = 0;
  let refuse = true;
  const page = render(load('start-recent'), {
    insights: async () => loadInsights('full'),
    debrief: async () => { reads++; return reads === 1 ? debrief : { ...debrief, notes: [] }; },
    mute: async () => {
      if (refuse) throw new CoreError("wayPoint can't save that. Nothing was changed.", 503, 'store-unavailable');
      return full.coaching;
    },
  });
  page.click(page.all('button.fx-recent__item')[0]);
  await settle();
  const press = async () => {
    page.click(page.button('Mute'));
    page.click(page.all('[role="menuitem"]')[1]);
    await settle();
  };
  await press();
  assert.match(page.text('.wp-app__banner'), /can't save that/);
  assert.equal(reads, 1);
  refuse = false;
  await press();
  assert.deepEqual(page.coached, [['mute', 'slowEarlier', true], ['mute', 'slowEarlier', true]]);
  assert.equal(page.app.querySelector('.wp-coach'), null);
  assert.match(page.text('.wp-toast'), /Approach speed notes muted/);
  page.unmount();
});

test('every panel and figure opens How measured with the method and its version', async () => {
  const view = loadInsights('full');
  const { page } = await open('Insights');
  for (const tab of ['Insights', 'You', 'Aircraft', 'Airports', 'Evenings', 'Flights']) {
    page.click(link(page, tab, '.wp-tab'));
    const methods = page.all('.wp-measure .wp-measure__rows > div:last-child dd');
    assert.ok(methods.length > 0, tab);
    for (const method of methods) assert.ok(method.textContent!.includes(`Method ${view.method}`), `${tab}: ${method.textContent}`);
  }
  page.unmount();
});

test('every pattern names its series, so its ink has a colour', async () => {
  const { page } = await open('Insights');
  page.click(link(page, 'Evenings', '.wp-tab'));
  const patterns = page.all('.wp-chart pattern');
  assert.ok(patterns.length > 0);
  assert.deepEqual(patterns.filter((p) => !p.getAttribute('data-series')), []);
  page.unmount();
});

test('only last night is drawn full among the evenings', async () => {
  const { page } = await open('Insights');
  page.click(link(page, 'Evenings', '.wp-tab'));
  const bars = page.all('.wp-chart__svg rect.wp-chart__bar');
  assert.ok(bars.length > 1);
  assert.equal(bars.filter((bar) => bar.getAttribute('data-kind') !== 'quiet').length, 1);
  assert.notEqual(bars.at(-1)!.getAttribute('data-kind'), 'quiet');
  page.unmount();
});

test('two steps of wayPoint side by side are drawn as the one piece they were', async () => {
  const view = loadInsights('full'), drawn = async (pieces: Piece[]) => {
    view.evenings.last!.pieces = pieces;
    const page = await tabbed(view, 'Evenings'), html = page.app.querySelector('[aria-labelledby="evening-title"]')!.innerHTML;
    page.unmount();
    return html.replace(/_r_\w+_/g, '');
  };
  const rest: Piece = { kind: 'unknown', from: 12, to: view.evenings.last!.minutes, step: null };
  const two = await drawn([{ kind: 'waypoint', from: 0, to: 5, step: 'plan' }, { kind: 'waypoint', from: 5, to: 12, step: 'file' }, rest]);
  assert.equal(two, await drawn([{ kind: 'waypoint', from: 0, to: 12, step: 'plan' }, rest]));
  assert.match(two, /12 min/);
});

test('chart marks look as their legend says, months are short and the calendar is labelled', async () => {
  const { page } = await open('Insights');
  page.click(link(page, 'You', '.wp-tab'));
  const scores = page.all('[aria-labelledby="scores-title"] .wp-chart__svg circle.wp-chart__dot');
  assert.ok(scores.length > 0);
  assert.ok(scores.every((dot) => dot.hasAttribute('data-kind')), 'a dot with no kind is hollow');
  assert.ok(page.all('.wp-chart__lines path').every((line) => line.hasAttribute('data-kind')));
  const [rate, , calendar, , byAircraft] = page.all('main .wp-chart');
  const words = (chart: Element) => [...chart.querySelectorAll('.wp-chart__svg .wp-chart__tick--words')].map((t) => t.textContent!);
  for (const chart of [rate, byAircraft]) {
    assert.ok(words(chart).length > 1);
    assert.ok(words(chart).every((word) => /^[A-Z][a-z]{2}$/.test(word)), words(chart).join(', '));
  }
  assert.ok(['Mon', 'Wed', 'Fri', 'Sun'].every((day) => words(calendar).includes(day)));
  assert.ok(words(calendar).some((word) => word === 'Dec'));
  assert.equal(calendar.querySelectorAll('svg.wp-chart__svg svg').length, 0);
  assert.match(calendar.querySelector('svg.wp-chart__svg')!.getAttribute('viewBox') ?? '', /^0 0 \d+ \d+$/);
  page.unmount();
});

const TAXI = '[aria-labelledby="taxi-title"]';
const tabbed = async (view: Insights, tab: string) => {
  const { page } = await open('Insights', view);
  if (tab !== 'Insights') page.click(link(page, tab, '.wp-tab'));
  return page;
};
const labels = (page: Page) => page.all('main .wp-chart__svg').map((svg) => svg.getAttribute('aria-label')!);

test('Save posts the version the goal form was opened with, whatever answered since', async () => {
  const view = structuredClone(full);
  view.coaching.muted = [{ topic: 'slowEarlier', until: null }];
  const { page } = await open('Insights', view, {
    unmute: async () => coaching({ muted: [], version: 'another screen' }),
    saveGoals: async () => full.coaching,
  });
  page.click(page.button('Change'));
  page.click(page.button('Turn on'));
  await settle();
  page.click(page.button('Save'));
  await settle();
  assert.equal(page.coached[1][2], view.coaching.version);
  page.unmount();
});

/** The full set with two values of every figure not told. */
function patchy(): Insights {
  const view = structuredClone(full);
  const cut = (figure: Figure) => { figure.of = figure.counted + 2; };
  cut(view.you.blockMinutes);
  cut(view.you.rate.last10);
  view.you.trend.of = view.you.trend.points.length + 2;
  for (const t of view.types) [t.blockMinutes, t.rate, ...t.airframes.flatMap((a) => [a.blockMinutes, a.rate])].forEach(cut);
  for (const a of view.airports.airports) [a.rate, a.taxiIn, a.taxiOut].forEach(cut);
  for (const r of view.airports.routes) [r.blockMinutes, r.againstPlan].forEach(cut);
  return view;
}
const times = (text: string, words: string) => text.split(words).length - 1;
const untold = '2 without a value';

test('every median and total says how many values could not be told', async () => {
  const view = patchy();
  const page = await tabbed(view, 'You');
  for (const tile of page.all('.wp-vital').slice(1, 3)) assert.match(tile.textContent!, /2 without a value/);
  assert.match(page.text('main'), /2 flights in your logbook have no block time/);
  assert.match(page.all('.wp-chart__caption')[0].textContent!, /2 landings without a landing rate/);
  page.click(link(page, 'Aircraft', '.wp-tab'));
  for (const card of page.all('.wp-type-card .wp-facts')) assert.equal(times(card.textContent!, untold), 2);
  assert.match(labels(page)[0], /2 without a value/);
  assert.match(page.text('.wp-chart__caption'), /2 without a value/);
  page.click(page.all('.wp-type-card[href]')[0]);
  for (const row of page.all('.wp-table tbody tr')) assert.equal(times(row.textContent!, untold), 2);
  assert.equal(times(page.text('main .wp-facts'), untold), 2);
  assert.match(page.text('main'), /2 landings on this type without a landing rate/);
  page.click(link(page, 'Airports', '.wp-tab'));
  for (const row of page.all('.wp-table tbody tr')) assert.equal(times(row.textContent!, untold), view.airports.routes[0].againstPlan.value === null ? 1 : 2);
  page.click(page.all('a.wp-list-row')[0]);
  assert.match(page.all('.wp-vital')[0].textContent!, /2 without a value/);
  assert.match(page.all('.wp-vital')[2].textContent!, /in: 2 without a value.*out: 2 without a value/);
  assert.match(page.text(TAXI), /in: 2 without a value.*out: 2 without a value/);
  page.unmount();
});

test('a figure with nothing told says so without a unit', async () => {
  const view = structuredClone(full);
  const none = (figure: Figure) => Object.assign(figure, { value: null, counted: 0 });
  none(view.you.blockMinutes);
  none(view.you.rate.last10);
  view.you.latelyMinutes = 0;
  const home = view.airports.airports[0];
  [home.rate, home.taxiIn, home.taxiOut].forEach(none);
  const page = await tabbed(view, 'Insights');
  assert.match(page.text('.ix-form'), /Touchdown not recorded/);
  page.click(link(page, 'You', '.wp-tab'));
  assert.doesNotMatch(page.text('.wp-stats'), /not recorded ?(h|ft\/min)|0 h since/i);
  page.click(link(page, 'Airports', '.wp-tab'));
  page.click(page.all('a.wp-list-row')[0]);
  assert.doesNotMatch(page.text('main'), /not recorded ?(min|ft\/min)/i);
  page.unmount();
});

test('one flight draws no trend and no median of one, on any tab', async () => {
  const view = loadInsights('one');
  let page = await tabbed(view, 'You');
  assert.equal(labels(page).filter((l) => /Touchdown rate|Block hours/.test(l)).length, 0);
  page.click(link(page, 'Aircraft', '.wp-tab'));
  assert.equal(page.app.querySelector('main .wp-chart'), null);
  page.click(page.all('.wp-type-card[href]')[0]);
  assert.equal(page.app.querySelector('main .wp-chart'), null);
  page.click(link(page, 'Airports', '.wp-tab'));
  for (const code of view.airports.airports.map((a) => a.code)) {
    page.click(page.all('a.wp-list-row').find((row) => row.textContent!.includes(code))!);
    assert.match(page.text(TAXI), /A chart starts with two visits/, code);
    assert.equal(page.app.querySelector(`${TAXI} .wp-chart`), null, code);
    page.click('.wp-page__crumb a');
  }
  page.click(link(page, 'Evenings', '.wp-tab'));
  assert.doesNotMatch(page.text('main'), /Your median is/);
  assert.equal(labels(page).filter((l) => l.startsWith('Minutes from Dispatch')).length, 0);
  page.unmount();
});

test('four flights draw no trend on any tab', async () => {
  const page = await tabbed(loadInsights('four'), 'Evenings');
  assert.doesNotMatch(page.text('main'), /Your median is/);
  assert.equal(labels(page).filter((l) => l.startsWith('Minutes from Dispatch')).length, 0);
  assert.match(page.text('main'), /A trend starts with your fifth flight/);
  page.click(link(page, 'You', '.wp-tab'));
  assert.equal(labels(page).filter((l) => l.startsWith('Touchdown rate')).length, 0);
  page.click(link(page, 'Aircraft', '.wp-tab'));
  page.click(page.all('.wp-type-card[href]')[0]);
  assert.equal(page.app.querySelector('main .wp-chart'), null);
  page.unmount();
});

test('an older latest evening is named by its date', async () => {
  const view = structuredClone(full);
  view.today = '2026-03-01';
  const page = await tabbed(view, 'Evenings');
  const legend = page.all('main .wp-legend').map((l) => l.textContent).join(' ');
  assert.doesNotMatch(legend, /Last night/);
  assert.match(legend, /9 Jan/);
  page.unmount();
});

test('each chart says its own values in words', async () => {
  const view = structuredClone(full);
  const page = await tabbed(view, 'You');
  const has = (start: string, value: string) => {
    const label = labels(page).find((l) => l.startsWith(start));
    assert.ok(label?.includes(value), `${start} without ${value}: ${label}`);
  };
  const day = view.you.calendar.days.find((d) => d.flights > 1)!;
  has(`${view.you.calendar.days.length} days`, `${dayText(day.date, view.you.calendar.to)} (${day.flights} flights)`);
  const cell = view.you.hours.cells[0];
  has('Flights by weekday', `${String(cell.hour).padStart(2, '0')} to ${String(cell.hour + 2).padStart(2, '0')}: ${cell.flights}`);
  const [series] = view.you.byAircraft.series;
  has('Block hours', `${series.name}: `);
  has('Block hours', blockText(series.minutes.at(-1)!));
  has('Touchdown rate', `${view.you.trend.points.at(-1)!.rate.toFixed(0)} ft/min`);
  page.click(link(page, 'Evenings', '.wp-tab'));
  has('Minutes from Dispatch', `9 Jan: ${blockText(view.evenings.bars.at(-1)!.minutes)}`);
  page.click(link(page, 'Airports', '.wp-tab'));
  page.click(page.all('a.wp-list-row')[0]);
  const visit = view.airports.airports[0].log[0];
  has('Taxi in and out', `${dayText(visit.date, view.today)}: ${Math.round(visit.in!)} min in, ${Math.round(visit.out!)} min out`);
  page.click(link(page, 'Aircraft', '.wp-tab'));
  page.click(page.all('.wp-type-card[href]')[0]);
  has('Touchdown rate', `${view.types[0].trend.points.at(-1)!.rate.toFixed(0)} ft/min`);
  page.unmount();
});

test('a goal none of the last flights met does not read as zero', async () => {
  const view = structuredClone(full);
  view.coaching.goals = [{ id: 'stable', chosen: true, from: null, to: null, last: [false, false], met: 0, unjudged: 3, try: null }];
  const page = await tabbed(view, 'Insights');
  assert.match(page.text('.wp-goal'), /Not yet in your last 2.*3 flights can't be judged/);
  page.unmount();
});

test('with nothing to pick from, the focus panel says so', async () => {
  const view = structuredClone(full);
  view.coaching.goals = [];
  const page = await tabbed(view, 'Insights');
  assert.match(page.text('main'), /wayPoint can't pick a goal yet/);
  page.unmount();
});

test('the evening median says how many flights could not be told', async () => {
  const view = structuredClone(full);
  view.evenings.median = { value: 52, counted: 3, of: 40 };
  const page = await tabbed(view, 'Evenings');
  assert.match(page.text('main'), /Your median is 52 min \(37 without a value\)/);
  page.unmount();
});

test('one told evening is no median, and the count is said beside the reason', async () => {
  const view = structuredClone(full);
  view.evenings.median = { value: 52, counted: 1, of: 40 };
  view.evenings.bars = view.evenings.bars.slice(-1);
  const page = await tabbed(view, 'Evenings');
  assert.match(page.text('main'), /two evenings that can be told\. 39 without a value\./);
  page.unmount();
});
