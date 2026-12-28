// The flights behind a number (G5): every number that is underlined opens as many flights as it says, few flights look like no finding, and the way back.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, afterEach, test } from 'node:test';
import { act, clipboard, close, document, source, window, type Page } from '../../testing/dom.ts';
import { pageFor } from '../../testing/answerViews.ts';
import { openLine } from '../../testing/line.ts';
import { settle } from '../../testing/logbook.ts';
import { historyAt } from '../../testing/logbookViews.ts';
import { answersFor, keptSets, setOf } from '../../testing/setPages.ts';
import { load, loadInsights } from '../../testing/snapshots.ts';
import { focusViews } from '../../testing/focusViews.ts';
import { goViews } from '../../testing/goViews.ts';
import { landingCases } from '../../testing/landingViews.ts';
import { openLanding } from '../../testing/landingPages.ts';
import { openSet } from '../../testing/openBook.ts';
import { LATE, setViews, sideOf, type SetCase } from '../../testing/setViews.ts';
import type { SetKey } from '../../stage/insights/set.ts';
import type { ApproachesView, FlightSetView, Insights } from '../../state.ts';

Object.assign(globalThis, { ResizeObserver: class { observe() {} unobserve() {} disconnect() {} } });
let end = () => {};
after(close);
afterEach(async () => { end(); end = () => {}; await settle(); window.history.replaceState(null, '', '/'); });

const approaches = () => JSON.parse(readFileSync(new URL('../../../../../tests/fixtures/insights-pages/approaches.json', import.meta.url), 'utf8')) as ApproachesView;
const waits = () => !!document.querySelector('.wl-page-logbook__wait, [role="tabpanel"]:empty, .wl-page-logbook > :empty');
const long = async () => { for (let i = 0; i < 3; i++) await settle(); for (const by = Date.now() + 20_000; Date.now() < by && waits();) await settle(); };
const back = async (by = -1) => { await act(async () => { window.history.go(by); }); await long(); };
async function openAt(at: string, view: Insights, flightSet: (set: string) => Promise<FlightSetView>) {
  end();
  window.history.replaceState(null, '', `/?p=logbook&tab=${at}`);
  const line = await openLine(load('start-recent'), { insights: async () => structuredClone(view), history: async () => historyAt(), answerPage: pageFor(view), approaches: async () => approaches(), seen: async () => ({ id: 'stable', type: null, at: view.now }) as never, flightSet });
  end = line.end;
  await long();
  return line.page;
}
const { csvOf } = await source('/src/stage/insights/csv.ts') as typeof import('../../stage/insights/csv.ts');
const options = () => [...document.querySelectorAll<HTMLElement>('[role="option"]')];
const doors = (page: Page) => page.all('[data-press="fs.open"]'), title = (page: Page) => page.all('#logbook-part h2')[0]?.textContent ?? '', press = async (page: Page, on: Element) => { (on as HTMLElement).focus(); page.click(on); await long(); };
const numberIn = (text: string) => Number(/(?:^|Show )([\d,]+)/.exec(text)![1].replaceAll(',', ''));

test('risk 3: on every page of the example logbook, with none, one, four and forty flights, each number that opens something opens as many flights', async () => {
  for (const name of ['none', 'one', 'four', 'full']) {
    const view = loadInsights(name), kept = keptSets(name), core = answersFor(view, kept), opened = new Set<string>();
    const pages = [
      'Insights', 'Flights', 'You', 'Aircraft', 'Airports', ...view.answers.answers.filter((a) => a.state === 'answered').map((a) => `Insights&q=${a.id}`),
      ...view.types.map((t) => `Aircraft&key=${t.key}`), ...view.airports.airports.map((a) => `Airports&key=${a.code}`), ...view.chapters.years.map((y) => `You ${y.year.year}`),
    ];
    for (const at of pages) {
      const [address, year] = at.split(' '), page = await openAt(address, view, core), say = (n: number) => `${name}, ${at}, number ${n}`;
      const way = page.all('[data-press="you.year"]').find((b) => b.textContent!.includes(year));
      if (year && !way) continue;
      if (way) await press(page, way);
      for (const more of ['ac.airframes.all', 'ap.all', 'ap.routes.all', 'you.months']) for (const b of page.all(`[data-press="${more}"]`)) await press(page, b);
      const here = title(page);
      const follow = async (n: number) => {
        const door = doors(page)[n], number = numberIn(door.textContent!);
        await press(page, door);
        const set = decodeURIComponent(/&set=(.*)$/.exec(window.location.search)?.[1] ?? '');
        assert.equal(numberIn(title(page)), number, `${say(n)}: ${set}`);
        assert.equal(kept[set].split(' ').length, number, say(n));
        assert.equal(page.all('[data-press="log.open"]').length, Math.min(number, 12), say(n));
        assert.equal(document.activeElement!.id, 'set', say(n));
        opened.add(set);
        if (n % 2) await back(); else await press(page, page.find('[data-press="fs.back"]'));
        assert.equal(title(page), here, say(n));
        assert.ok(document.activeElement === doors(page)[n], `${say(n)}: the focus is on it again`);
      };
      for (let n = 0; n < doors(page).length; n++) await follow(n);
      // In a drawing only the chosen day, hour or month has its number: each is chosen once.
      for (const drawing of ['you.day', 'you.hour', 'you.weekday', 'year.month']) {
        const field = () => page.find(`[data-press="${drawing}"]`), chart = () => field().parentElement!, said = () => chart().querySelector('.wl-chart__say')!.textContent!;
        const move = (key: string) => { field().focus(); page.key(key); };
        if (!page.all(`[data-press="${drawing}"]`).length) continue;
        move('Home');
        for (let last = ''; said() !== last; move('ArrowRight')) {
          last = said();
          for (let k = 0; k < chart().querySelectorAll('[data-press="fs.open"]').length; k++) await follow(doors(page).indexOf(chart().querySelectorAll('[data-press="fs.open"]')[k] as HTMLElement));
        }
      }
    }
    // Numbers the pages have only in words, in a press of its own, or not at all: a taxi time, the goals to choose from, a month's approaches and its route, and a year of under ten flights.
    const silent = /^from=[^;]*$|^type=[^;]*;last=20;missed=|^month=.*;app=stable$|^route=.*;(month|year)=|^year=/;
    assert.deepEqual(Object.keys(kept).filter((set) => !opened.has(set) && !silent.test(set)), [], `${name}: every other set the core gives has its number on a page`);
  }
});

/** Every count with a set in what the core sends, as FlightSetTests.cs finds them. */
function countsIn(node: unknown, found: [set: string, n: number][] = []) {
  if (!node || typeof node !== 'object') return found;
  const body = node as Record<string, unknown>;
  for (const [path, set] of Object.entries(body.sets ?? {})) found.push([set as string, path.split('.').reduce((at, step) => at[step], body as any) as number]);
  for (const [name, value] of Object.entries(body)) if (name !== 'sets') countsIn(value, found);
  return found;
}
test('risk 3: so does each number of what the example logbook is too small for: a goal, what goes with it, the next flight and the wind', async () => {
  const pages: [string, Insights, (() => Promise<{ page: Page; end: () => void }>) | null, number][] = [
    ['a goal and what goes with it', focusViews.goal(), null, 8], ['the next flight', goViews.planned(), null, 1],
    ['the wind', landingCases.wind().insights, null, 2],
  ];
  for (const [name, view, , least] of pages) {
    const wind = name === 'the wind' ? landingCases.wind() : null, counts = new Map(countsIn(wind ? [view, wind.given] : view)), core = async (set: string) => setOf(set, Array.from({ length: counts.get(set)! }, (_, i) => view.logbook[i]?.id ?? `x${i}`));
    let page: Page;
    if (wind) { end(); const line = await openLanding(wind, { flightSet: core }); end = line.end; page = line.page; } else page = await openAt('Insights', view, core);
    assert.ok(doors(page).length >= least, `${name}: ${doors(page).length}`);
    for (let n = 0; n < doors(page).length; n++) {
      const number = numberIn(doors(page)[n].textContent!);
      await press(page, doors(page)[n]);
      const set = decodeURIComponent(/&set=(.*)$/.exec(window.location.search)![1]);
      assert.deepEqual([numberIn(title(page)), counts.get(set)], [number, number], `${name}: ${set}`);
      await press(page, page.find('[data-press="fs.back"]'));
    }
  }
});

test('risk 3: where the flights were read again since the page of the number, both numbers are said, never two without a word', async () => {
  const view = loadInsights('full'), kept = keptSets('full'), core = answersFor(view, kept);
  const page = await openAt('Airports', view, async (set) => { const all = await core(set); return { ...all, count: all.count! - 1, ids: all.ids.slice(1) }; }), door = doors(page)[0], number = numberIn(door.textContent!);
  await press(page, door);
  assert.equal(numberIn(title(page)), number - 1);
  assert.match(page.text('main'), new RegExp(`You pressed ${number}\\. Your flights have been read again since then, and now it is ${number - 1}\\.`));
});

test('risk 1: under 8 flights nothing is a middle and nothing stands beside another, on either side', async () => {
  const one = setViews.late(), { insights } = one, facts = async (these: number, others: number) => {
    end();
    const rows = insights.logbook.slice(0, these), rest = insights.logbook.slice(these, these + others);
    const line = await openSet({ insights, set: LATE, view: setOf(LATE, rows.map((r) => r.id), { type: 'XTWN', these: sideOf(rows, insights), others: sideOf(rest, insights) }) } as SetCase);
    end = line.end;
    return { values: line.page.all('.wl-value').length, text: line.page.text('[data-v="fs.middles"]') };
  };
  for (const others of [7, 8, 40]) assert.deepEqual(await facts(7, others), { values: 0, text: '7 flights: too few for a middle.' });
  const few = await facts(8, 7);
  assert.equal(few.values, 3);
  assert.doesNotMatch(few.text, /others/);
  const enough = await facts(8, 8);
  assert.equal(enough.values, 3);
  assert.match(enough.text, /the others [\d.]+ G/);
  // No reason is given for what goes together, and nothing is praised.
  assert.doesNotMatch(enough.text, /because|better|worse|good|well|pilots/i);
});

test('risk 2: three steps down from a number and back, by the page and by the browser, are the same pages with their choices', async () => {
  const view = loadInsights('full'), core = answersFor(view, keptSets('full'));
  for (const by of ['page', 'browser']) {
    const page = await openAt('You', view, core), up = async (name: string) => { if (by === 'page') await press(page, page.find(`[data-press="${name}"]`)); else await back(); };
    const said = () => page.find('[data-press="you.weekday"]').getAttribute('aria-valuetext'), field = page.find('[data-press="you.weekday"]');
    field.focus();
    page.key('End');
    const day = said(), door = page.find('[data-press="you.weekday"]').parentElement!.querySelector('[data-press="fs.open"]')!, words = door.textContent, main = page.find('main');
    main.scrollTop = 400;
    await press(page, door);
    const flights = title(page);
    assert.equal(numberIn(flights), numberIn(words!));
    const drawn = () => page.text('[data-press="fs.measure"][aria-checked="true"]');
    page.click(page.all('[data-press="fs.measure"]').find((o) => o.textContent === 'Start of descent')!);
    assert.equal(drawn(), 'Start of descent');
    main.scrollTop = 200;
    const row = page.find('[data-press="log.open"]');
    await press(page, row);
    assert.match(window.location.search, /&flight=/);
    assert.equal(page.text('[data-press="fl.back"]'), 'These flights');
    await up('fl.back');
    assert.deepEqual([title(page), drawn(), main.scrollTop], [flights, 'Start of descent', 200], by);
    assert.ok(document.activeElement === page.find('[data-press="log.open"]'), by);
    await up('fs.back');
    assert.deepEqual([page.all('#you').length, said(), main.scrollTop, document.activeElement!.textContent], [1, day, 400, words], by);
  }
});

test('each condition is chosen and taken away by itself, the others stay, and the focus stays on it', async () => {
  const view = loadInsights('full'), core = async (set: string) => setOf(set, view.logbook.slice(0, 9).map((r) => r.id)), at = () => decodeURIComponent(/&set=(.*)$/.exec(window.location.search)?.[1] ?? '');
  const page = await openAt(`Flights&set=${encodeURIComponent('type=XTWN;last=20;down=late')}`, view, core), steps = window.history.length;
  const pick = async (label: string, option: string) => {
    const box = page.all('[data-press="fs.pick"]').find((b) => b.textContent!.startsWith(label))!;
    box.focus();
    page.key('ArrowDown');
    page.click(options().find((o) => o.textContent!.startsWith(option))!);
    await long();
    assert.ok(document.activeElement === box, `${label}: ${option}`);
  };
  assert.deepEqual(page.all('[data-press="fs.pick"]').map((b) => b.dataset.chosen), ['true', 'false', 'false', 'true', 'false', 'false']);
  await pick('Touchdown', 'Soft');
  assert.equal(at(), 'type=XTWN;last=20;down=late;word=soft');
  await pick('Type', 'Any');
  assert.equal(at(), 'last=20;down=late;word=soft');
  await pick('Start of descent', 'Any');
  assert.equal(at(), 'last=20;word=soft');
  assert.equal(window.history.length, steps, 'a choice is no step of the browser');
  await press(page, page.button('Take away: the last 20'));
  assert.equal(at(), 'word=soft');
  // Without any condition these are all flights: their tab.
  page.click(page.all('[data-press="fs.pick"]').find((b) => b.textContent!.startsWith('Touchdown'))!);
  page.click(options()[0]);
  await long();
  assert.deepEqual([at(), page.all('#set').length, document.activeElement!.textContent], ['', 0, 'Flights']);
  // On Flights the first choice opens a set, one step down.
  page.click(page.all('[data-press="fs.pick"]')[0]);
  page.click(options()[1]);
  await long();
  assert.match(at(), /^type=\w+$/);
  await back();
  assert.equal(page.all('#set').length, 0);
});

test('an address with a set that wayPoint does not know says so, and leads to all flights', async (t) => {
  // East of UTC the last moment of the year 9999 is in the year 10000.
  const zone = process.env.TZ, last = '253402300799999';
  process.env.TZ = 'Pacific/Auckland';
  t.after(() => { if (zone === undefined) delete process.env.TZ; else process.env.TZ = zone; });
  assert.equal(new Date(Number(last)).getFullYear(), 10000);
  const huge = '9'.repeat(19), bad: Record<SetKey, string> = {
    type: '%25zz', since: 'abc', before: '-1', last: 'abc', reg: '%25', from: 'abc', to: 'abc', route: 'XEXA', rwy: '99', year: '0', month: '2026-13', day: '2026-13-45', wd: '7', hour: '24', eve: '2', len: 'x', wind: '3', down: 'constructor', app: 'zzz', word: 'zzz', missed: 'zzz',
  };
  for (const set of ['type=XTWN;flaps=1', 'nothing', 'day=abc', `since=${last}`, `before=${last}`, ...Object.entries(bad).flatMap(([key, value]) => [`${key}=${value}`, `${key}=${huge}`])]) {
    const page = await openAt(`Flights&set=${encodeURIComponent(set)}`, loadInsights('full'), answersFor(loadInsights('full'), {}));
    assert.equal(title(page), "wayPoint can't show these flights", set);
    await press(page, page.find('[data-press="fs.all"]'));
    assert.deepEqual([window.location.search, page.all('#set').length], ['?p=logbook&tab=Flights', 0], set);
  }
});

test('under five flights there is no choice, but every condition is there to be taken away, and so are all of them', async () => {
  const view = loadInsights('four'), { page } = { page: await openAt(`Flights&set=${encodeURIComponent('type=XTWN;last=20;down=late')}`, view, async (set) => setOf(set, [view.logbook[0].id])) };
  const loose = () => page.all('[data-press="fs.off"]').map((b) => b.textContent);
  assert.deepEqual([page.all('[data-press="fs.pick"]').length, loose()], [0, ['XTWN', 'The last 20', 'Started down more than 2 min late']]);
  await press(page, page.button('Take away: started down more than 2 min late'));
  assert.deepEqual([loose(), window.location.search], [['XTWN', 'The last 20'], `?p=logbook&tab=Flights&set=${encodeURIComponent('type=XTWN;last=20')}`]);
  await press(page, page.find('[data-press="fs.all"]'));
  assert.equal(window.location.search, '?p=logbook&tab=Flights');
});

test('the copy of a set holds its flights and no other of the book', async () => {
  const view = loadInsights('full'), these = [view.logbook[1], view.logbook[4], view.logbook[30]];
  const page = await openAt('Flights&set=year%3D2025', view, async (set) => setOf(set, these.map((r) => r.id)));
  clipboard.text = null;
  await press(page, page.button('Copy as CSV'));
  assert.ok(clipboard.text === csvOf(view, these));
  assert.equal(clipboard.text!.trim().split(/\r?\n/).length, 4);
});

test('a 0 is plain text; a number in a word and one of a thousand and more open their flights', async () => {
  const view = loadInsights('full'), answer = view.answers.answers.find((a) => a.id === 'stable')!;
  Object.assign(answer, { state: 'answered', alone: false, count: 1067, of: 1067, sets: { count: 'last=100', 'values.stable': 'app=stable', 'values.notAt500': 'app=un5', 'values.goneAround': 'app=ga' } });
  Object.assign(answer.values, { stable: 0, notAt500: 1, goneAround: 2 });
  const page = await openAt('Insights&q=stable', view, async (set) => setOf(set, view.logbook.slice(0, 2).map((r) => r.id)));
  assert.equal(title(page).replaceAll('\u00a0', ' '), '0 of 1067 times. Once still not stable at 500 ft, and landed. Gone around twice.');
  const inTitle = page.all('#logbook-part h2')[0].querySelectorAll('[data-press="fs.open"]');
  assert.deepEqual([...inTitle].map((d) => d.textContent), ['1067', 'Once', 'twice']);
  await press(page, inTitle[2]);
  assert.deepEqual([title(page), window.location.search], ['2 flights', '?p=logbook&tab=Flights&set=app%3Dga']);
});
