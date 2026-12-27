// The gallery's scene of the flights behind a number is the page: its data are the page's words, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/logbook/setScene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { act, close, createElement, createRoot, document, source, window } from '../../testing/dom.ts';
import { airports } from '../../testing/logbookViews.ts';
import { openSet } from '../../testing/openBook.ts';
import { choiceWords, drawnPickers } from '../../testing/setScene.ts';
import { setViews, type SetCase } from '../../testing/setViews.ts';

after(close);
const set = await source('/src/stage/insights/set.ts') as typeof import('../../stage/insights/set.ts');
const log = await source('/src/stage/logbook.ts') as typeof import('../../stage/logbook.ts');
const { backTo } = await source('/src/stage/insights/flight.ts') as typeof import('../../stage/insights/flight.ts');
const { readingWords } = await source('/src/reading.ts') as typeof import('../../reading.ts');
const { airportLine } = await source('/src/airports.ts') as typeof import('../../airports.ts');
const nameOf = (code: string) => airportLine(airports.find((a) => a.icao === code));

function drawnOf({ insights: view, set: of, view: told }: SetCase) {
  const conditions = set.conditionsOf(of);
  if (told === 'unknown' || !conditions) return { title: set.words.cant, lead: set.words.cantWhy, cant: true, pickers: null, loose: [], middles: null, left: [], points: null, flights: null };
  const there = typeof told === 'string' || 'refused' in told ? null : told, { title, lead, loose } = set.headOf(there && there.count, conditions, view);
  const base = { title, lead, loose, none: there?.count === 0 || !set.hasPickers(view) || undefined, pickers: drawnPickers(conditions, view), middles: null, left: [], points: null, flights: null };
  if (!there) return told === 'reading' ? { ...base, reading: readingWords('logbook') } : { ...base, unread: (told as { refused: string }).refused };
  const rows = view.logbook.filter((r) => there.ids.includes(r.id)), options = set.measureOptions(view), drawn = set.pointsOf(rows, set.FIRST_MEASURE, view);
  return {
    ...base, middles: set.middlesOf(there, rows, conditions, view), left: set.leftSay(there),
    points: rows.length > 1 ? { measure: options.find((o) => o.id === set.FIRST_MEASURE), options, ...(typeof drawn === 'string' ? { empty: drawn } : { drawn }) } : null,
    flights: rows.length ? { title: rows.length > 1 ? set.words.title : set.words.one, rows: log.flightRows(view, nameOf, log.FIRST, rows), more: rows.length > log.FIRST ? log.list.more : null } : null,
  };
}

test('the scene has the data of the page, and draws what the page draws', async () => {
  Object.assign(globalThis, { ResizeObserver: class { observe() {} unobserve() {} disconnect() {} } });
  const file = new URL('../../../../../design-system/line/scenes/insights-set.json', import.meta.url), { words } = set;
  const now = JSON.parse(JSON.stringify({
    words: { back: backTo({ tab: 'logbook' }), all: words.all, unread: words.unread, again: words.again, show: words.show, open: words.open, copy: log.list.copy }, columns: log.list.columns,
    choices: choiceWords(), drawn: Object.fromEntries(Object.entries(setViews).map(([name, view]) => [name, drawnOf(view())])),
  }));
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  const { default: Scene } = await source('/src/ui/gallery/scenes/insights-set.tsx');
  const drawn = () => document.querySelector('.wl-page-logbook__part')!.outerHTML.replace(/(id="|url\(#|(labelledby|describedby|controls)=")[^")]*/g, '$1').split(/(?=<)/);
  for (const [name, view] of Object.entries(setViews)) {
    const { end } = await openSet(view()), shown = drawn();
    end();
    window.history.replaceState(null, '', '/');
    document.body.innerHTML = '';
    const root = createRoot(document.body.appendChild(document.createElement('div')));
    act(() => root.render(createElement(Scene, { view: name })));
    // The first of what differs, not all of it: a drawing is long.
    const here = drawn(), at = here.findIndex((part, i) => part !== shown[i]);
    assert.deepEqual([here[at], here.length], [shown[at], shown.length], name);
    act(() => root.unmount());
  }
});
