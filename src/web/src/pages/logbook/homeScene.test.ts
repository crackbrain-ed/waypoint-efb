// The gallery's scene of Insights is the page itself: its data are the page's words, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/logbook/homeScene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { act, close, createElement, createRoot, document, source } from '../../testing/dom.ts';
import { homeViews } from '../../testing/homeViews.ts';
import { drawnFocus } from '../../testing/focusScene.ts';
import { drawnForm } from '../../testing/formScene.ts';
import { drawnGo } from '../../testing/goScene.ts';
import { drawnPassport } from '../../testing/passportScene.ts';
import { openLogbook } from '../../testing/logbook.ts';
import { airports, type LogbookView } from '../../testing/logbookViews.ts';

after(close);
const log = await source('/src/stage/logbook.ts') as typeof import('../../stage/logbook.ts');
const hist = await source('/src/stage/history.ts') as typeof import('../../stage/history.ts');
const home = await source('/src/stage/insights/last.ts') as typeof import('../../stage/insights/last.ts');
const { groupsOf, words: answerWords } = await source('/src/stage/insights/answers.ts') as typeof import('../../stage/insights/answers.ts');
const { slipWords } = await source('/src/stage/insights/slip.ts') as typeof import('../../stage/insights/slip.ts');
const { chart, last20, words: words20 } = await source('/src/stage/insights/last20.ts') as typeof import('../../stage/insights/last20.ts');
const { skylineOf } = await source('/src/ui/lib/skyline.ts') as typeof import('../../ui/lib/skyline.ts');
const { airportLine } = await source('/src/airports.ts') as typeof import('../../airports.ts');
const nameOf = (code: string) => airportLine(airports.find((a) => a.icao === code)), city = (code: string | null) => code && skylineOf(code).replace('sky-', '');

function drawnOf({ told, insights: view, history }: LogbookView) {
  if (view === 'reading' || 'refused' in view) throw new Error('not a view of Insights');
  const last = home.lastFlight(view), { imported } = view;
  if (last) {
    const working = log.waitingSay(view, log.isRecording(told)) ?? undefined;
    const { id, ends, slip, strip, ...said } = last, { label, ...line } = chart;
    return { working, last: { ...said, presses: { flight: home.lastWords.flight, open: home.lastWords.open }, strip: strip && { ...home.stripWords, ...strip }, slip: slip && { ...slipWords, ...slip, cities: { from: city(ends.from), to: city(ends.to) } } }, focus: drawnFocus(view), answers: { title: answerWords.title, groups: groupsOf(view) }, last20: { words: { ...words20, many: words20.title(0).replace('0', '#'), one: words20.title(1) }, chart: line, label: label(0).replace('last 0', 'last #'), ...last20(view)! }, habits: drawnForm(view), go: drawnGo(view, false), been: drawnPassport(view), how: home.howHome(view) };
  }
  if (!imported) return { start: log.words.none, first: { says: log.words.first, ...home.firstPage, offer: hist.offerOf(history) } };
  return { start: log.words.none, imported: { says: home.importedSay(imported), name: log.list.imported, rows: log.importedRows(imported.rows, view.today, nameOf), broughtIn: { ...hist.broughtIn(imported, view.now, history), step: undefined, ask: hist.removal.ask } } };
}

test('the scene has the data of the page, and draws what the page draws', async () => {
  Object.assign(globalThis, { ResizeObserver: class { observe() {} unobserve() {} disconnect() {} } });
  const file = new URL('../../../../../design-system/line/scenes/insights.json', import.meta.url);
  const now = JSON.parse(JSON.stringify(Object.fromEntries(Object.entries(homeViews).map(([name, view]) => [name, drawnOf(view())]))));
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  const { default: Scene } = await source('/src/ui/gallery/scenes/insights.tsx');
  const plain = (part: Element) => part.outerHTML.replace(/(id="|url\(#|(labelledby|describedby|controls)=")[^")]*/g, '$1').split(/(?=<)/);
  const parts = () => [...document.querySelectorAll('.wl-page-logbook__part > *')].map(plain);
  for (const [name, view] of Object.entries(homeViews)) {
    const { end } = await openLogbook(view(), 'Insights'), drawn = parts();
    end();
    document.body.innerHTML = '';
    const root = createRoot(document.body.appendChild(document.createElement('div')));
    act(() => root.render(createElement(Scene, { view: name })));
    assert.ok(drawn.length > 1, name);
    assert.deepEqual(parts(), drawn, name);
    act(() => root.unmount());
  }
});
