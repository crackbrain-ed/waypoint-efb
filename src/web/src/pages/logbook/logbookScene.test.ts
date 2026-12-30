// The gallery's scene of the flights is the page itself: its data are the page's words, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/logbook/logbookScene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import type { Snapshot } from '../../state.ts';
import { act, close, createElement, createRoot, document, source } from '../../testing/dom.ts';
import { openLogbook } from '../../testing/logbook.ts';
import { drawnLast20 } from '../../testing/last20Scene.ts';
import { choiceWords, drawnPickers } from '../../testing/setScene.ts';
import { airports, atFoot, logbookViews, type LogbookView } from '../../testing/logbookViews.ts';

after(close);
const log = await source('/src/stage/logbook.ts') as typeof import('../../stage/logbook.ts');
const hist = await source('/src/stage/history.ts') as typeof import('../../stage/history.ts');
const { measured } = await source('/src/stage/insights/measured.ts') as typeof import('../../stage/insights/measured.ts');
const { headOf } = await source('/src/stage/head.ts') as typeof import('../../stage/head.ts');
const { placeLine } = await source('/src/stage/placeLine.ts') as typeof import('../../stage/placeLine.ts');
const { places } = await source('/src/pages/registry.ts') as typeof import('../registry.ts');
const { readingWords } = await source('/src/reading.ts') as typeof import('../../reading.ts');
const { unreadSay } = await source('/src/phrases.ts') as typeof import('../../phrases.ts');

const { airportLine } = await source('/src/airports.ts') as typeof import('../../airports.ts');
const nameOf = (code: string) => airportLine(airports.find((a) => a.icao === code));

function frameOf(told: Snapshot) {
  const { callsign, from, to, meta, clock } = headOf(told);
  return { title: log.words.title, about: placeLine(told, 'logbook'), places, header: { callsign, from, to, meta, clock, old: false }, tabs: Object.entries(log.tabNames).map(([id, text]) => ({ id, text })), tabsLabel: log.words.tabs };
}
function drawnOf({ told: now, insights: view, history, asks }: LogbookView) {
  if (view === 'reading') return { waiting: readingWords('logbook') };
  if ('refused' in view) return { unread: { ...unreadSay(log.words.unread, view.refused), again: log.words.again } };
  const none = view.flights === 0, start = none ? log.words.none : undefined, { imported } = view, told = imported && hist.broughtIn(imported, view.now, history);
  return {
    working: log.waitingSay(view, log.isRecording(now)) ?? undefined,
    landings: drawnLast20(view), first: none && !imported ? log.words.first : undefined, start,
    flights: none ? undefined : { count: log.countSay(view), copy: log.list.copy, left: log.leftOut(view), rows: log.flightRows(view, nameOf, log.FIRST), columns: log.list.columns, more: view.logbook.length > log.FIRST ? log.list.more : undefined, pickers: drawnPickers({}, view), how: log.howFlights(view) },
    imported: imported ? { name: log.list.imported, rows: log.importedRows(imported.rows, view.today, nameOf) } : undefined,
    broughtIn: told && imported ? { ...told, step: undefined, ask: hist.removal.ask } : undefined, offer: imported ? undefined : hist.offerOf(history), previewed: !imported && history.state !== 'idle',
    dialog: asks && imported ? { title: hist.removal.title, body: hist.removal.body(imported), keep: hist.removal.keep, remove: hist.removal.ask } : undefined,
  };
}

test('the scene has the data of the page, and draws what the page draws', async () => {
  Object.assign(globalThis, { ResizeObserver: class { observe() {} unobserve() {} disconnect() {} } });
  const file = new URL('../../../../../design-system/line/scenes/logbook.json', import.meta.url);
  const now = JSON.parse(JSON.stringify({ frame: frameOf(logbookViews.flights().told), measured, choices: choiceWords(), foot: atFoot, drawn: Object.fromEntries(Object.entries(logbookViews).map(([name, view]) => [name, drawnOf(view())])) }));
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  const { default: Scene } = await source('/src/ui/gallery/scenes/logbook.tsx');
  // The sky is the page's own, of the last known place: the scene has the flat ground.
  const plain = (shell: Element) => shell.outerHTML.replace(/(<div class="wl-sky-ground")[^>]*>/, '$1>').replace(/(id="|url\(#|(labelledby|describedby|controls)=")[^")]*/g, '$1').split(/(?=<)/);
  for (const [name, view] of Object.entries(logbookViews) as [string, () => LogbookView][]) {
    const now = view(), { page, end } = await openLogbook(now);
    if (now.asks) page.click(page.button('Remove the imported history'));
    const parts = () => [document.querySelector('.wl-app-shell')!, document.querySelector('.wl-dialog')].flatMap((e) => (e ? [plain(e)] : [])), drawn = parts();
    end();
    document.body.innerHTML = '';
    const root = createRoot(document.body.appendChild(document.createElement('div')));
    act(() => root.render(createElement(Scene, { view: name })));
    assert.deepEqual(parts(), drawn, name);
    act(() => root.unmount());
  }
});
