// The gallery's scene of the debrief is the page itself: its data are the model's, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/debrief/debriefScene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { act, close, createElement, createRoot, document, source } from '../../testing/dom.ts';
import { openDebrief } from '../../testing/debrief.ts';
import { activities as maps } from '../../wire/activities.ts';
import { debriefViews, drawnViews, unreadViews, type DebriefView, type UnreadView } from '../../testing/debriefViews.ts';
import { airports } from '../../testing/logbookViews.ts';

after(close);
const { debriefTop, noteOfAll } = await source('/src/stage/debrief/debrief.ts') as typeof import('../../stage/debrief/debrief.ts');
const { belowOf, headings } = await source('/src/stage/debrief/below.ts') as typeof import('../../stage/debrief/below.ts');
const { askOf, endLines, formOf } = await source('/src/stage/debrief/endSaid.ts') as typeof import('../../stage/debrief/endSaid.ts');
const { offlineAt } = await source('/src/stage/offline.ts') as typeof import('../../stage/offline.ts');
const { flown } = await source('/src/stage/going.ts') as typeof import('../../stage/going.ts');
const { seenTimes } = await source('/src/stage/debrief/path.ts') as typeof import('../../stage/debrief/path.ts');
const { legTo } = await source('/src/stage/leg.ts') as typeof import('../../stage/leg.ts');
const { headOf } = await source('/src/stage/head.ts') as typeof import('../../stage/head.ts');
const { measured } = await source('/src/stage/insights/measured.ts') as typeof import('../../stage/insights/measured.ts');
const { inParts } = await source('/src/stage/planPart.ts') as typeof import('../../stage/planPart.ts');
const { valueProps } = await source('/src/pages/stageParts.tsx') as typeof import('../stageParts.tsx');
const { inOrder } = await source('/src/stage/stepNote.ts') as typeof import('../../stage/stepNote.ts');
const { stepsLeft } = await source('/src/stage/debrief/report.ts') as typeof import('../../stage/debrief/report.ts');
const { counting } = await source('/src/stage/debrief/held.ts') as typeof import('../../stage/debrief/held.ts');
const { BACK, wholly } = await source('/src/pages/debrief/Debrief.tsx') as typeof import('./Debrief.tsx');
const { stepWords } = await source('/src/pages/fly/steps.ts') as typeof import('../fly/steps.ts');
const { skyAcross } = await source('/src/sky.ts') as typeof import('../../sky.ts');
const { lightOf } = await source('/src/stage/sky.ts') as typeof import('../../stage/sky.ts');
const { endsOf } = await source('/src/stage/light.ts') as typeof import('../../stage/light.ts');
const { moreOf } = await source('/src/stage/dialogs.ts') as typeof import('../../stage/dialogs.ts');
const { approachWords } = await source('/src/approachWords.ts') as typeof import('../../approachWords.ts');
const { airportLine, airportNames } = await source('/src/airports.ts') as typeof import('../../airports.ts');
const { places } = await source('/src/pages/registry.ts') as typeof import('../registry.ts');

// The names the Logbook has in the tests, for the flight that has just ended too.
airports.forEach((a) => airportNames.put(a));
const nameOf = (code?: string | null) => airportLine(airportNames.get(code));
function dataOf(view: DebriefView | UnreadView) {
  // The page has the plan as it was flown.
  const { debrief: d, own } = view, told = flown(view.told);
  const top = debriefTop(told, d, own, { lost: false, sent: false, unread: 'unread' in view ? view.unread : null, maps }, d ? offlineAt(d.aways ?? [], seenTimes(d)) : [])!, { callsign, from, to, free, meta, clock } = headOf({ ...top.told, now: told.now });
  const props = top.values.map((v) => ({ lead: v.lead, p: { ...wholly(valueProps(v, top.told.now, false)), more: v.more.rows.length ? { press: 'more.value', open: false } : undefined } }));
  const { sentence, net: { state, text, short, stale }, picture } = top, ends = endsOf(top.told, null, null), { heights, ...light } = lightOf(top.told, 'onStand', top.line, ends);
  const buttons = own ? (['filled', 'quiet', 'link'] as const).flatMap((kind) => { const b = top.buttons[kind]; return b ? [{ kind, icon: b.icon ?? undefined, label: b.label, press: b.press, disabled: b.disabled }] : []; }) : [{ kind: 'quiet', icon: 'chevron-left', label: BACK, press: 'deb.back', disabled: false }];
  const one = ({ press, label, icon, disabled }: { press: string; label: string; icon: string | null; disabled: boolean }) => ({ press, label, icon: icon ?? undefined, disabled });
  const noteOf = ({ filled, answers, ways }: ReturnType<typeof noteOfAll>) => { const outs = inOrder(ways); return { filled: filled ? one(filled) : undefined, answers: answers.map(one), outs: { on: outs.on.map(one), without: outs.without.map(one), stop: outs.stop.map(one) } }; };
  const counts = top.rows.some(counting), note = counts ? top.ending : top.note;
  return JSON.parse(JSON.stringify({
    ...(note && { note: noteOf(note) }), title: top.list.title, places, header: { callsign: callsign ?? undefined, from, to, meta: meta || undefined, clock, old: false }, free, act: top.act, net: { state, text, short, old: stale || undefined, work: !stale },
    questions: (counts ? top.rows : top.questions)?.map(({ key, sentence: q, presses, ...row }) => ({ key, sentence: { tone: q.tone, icon: q.icon, words: q.text, second: q.second, tag: q.tag, share: q.share, time: q.time, work: true }, ...(counting({ key, sentence: q, presses, ...row }) ? { presses: presses.map((b) => ({ kind: b.kind, ...one(b) })) } : { note: noteOf(noteOfAll(presses)) }) })) ?? null,
    sentence: (!counts || top.ending) && sentence ? { tone: sentence.tone, icon: sentence.icon, words: sentence.text, second: sentence.second, tag: sentence.tag, work: true } : null,
    outs: top.ways.outs.map(({ text, press, opens }) => ({ text, press, outside: opens })), menus: top.ways.menu.length > 0, lead: props.find((x) => x.lead)?.p ?? null, stops: Object.keys(top.stops).filter((id) => top.stops[id].rows.length), near: top.stops.on && { title: top.stops.on.title, rows: inParts(top.stops.on.rows, top.planSource), look: legTo(picture.model.nodes, 'on') }, values: props.filter((x) => !x.lead).map((x) => x.p), buttons, line: picture.model, label: picture.label, list: [...picture.list, ...(light.mark ? [light.mark.time] : [])],
    steps: stepsLeft(top.steps) && { under: 'ld', words: stepWords, ...stepsLeft(top.steps) }, activity: top.moves,
    around: { sky: { dark: skyAcross('dark', heights), light: skyAcross('light', heights) }, light, ground: false, airports: [], modes: {} },
    below: d && belowOf(d, false), ends: { from: d?.start?.from ?? null, to: d?.start?.to ?? null }, names: { from: nameOf(d?.start?.from), to: nameOf(d?.start?.to) }, words: headings, measured, approach: d && { approach: d.approach, gates: d.gates, metrics: d.metrics, limits: d.limits },
    end: d?.end ? endLines(d.end, top.above) : null, ask: d?.end?.said ? askOf(formOf(d.id, d.end), d.end) : null,
    waits: moreOf(told, false).count ?? undefined,
    empty: { cantTell: approachWords.cantTell(d?.approach?.reason ?? d?.approach?.flapsReason ?? null), noPath: approachWords.noPath(d?.gates?.[0]?.checks.find((c) => c.id === 'path')?.reason ?? null) },
  }));
}
/** Each mark has names of its own, and the page draws the type's own aircraft where the scene has one for all. */
const plain = (shell: Element) => {
  const copy = shell.cloneNode(true) as Element, aircraft = copy.querySelector('.wl-aircraft');
  aircraft?.replaceChildren();
  for (const more of copy.querySelectorAll('.wl-header__more, .wl-nav-rail__more')) more.remove();
  aircraft?.setAttribute('transform', aircraft.getAttribute('transform')!.replace(/ scale.*/, '').replace(/(translate\(\S+) \S+\)/, '$1)'));
  for (const said of copy.querySelectorAll('[id], [aria-labelledby], [aria-controls]')) for (const name of ['id', 'aria-labelledby', 'aria-controls']) if (said.hasAttribute(name)) said.setAttribute(name, '');
  return copy.outerHTML.replace(/url\(#[^)]*/g, 'url(#').split(/(?=<)/);
};

const drawnAll: Record<string, () => DebriefView | UnreadView> = { ...Object.fromEntries(drawnViews.map((name) => [name, debriefViews[name]])), ...unreadViews }, names = Object.keys(drawnAll);

test('the scene has the data of the page, and draws what the page draws', async () => {
  const file = new URL('../../../../../design-system/line/scenes/debrief.json', import.meta.url), { done, ...others } = Object.fromEntries(names.map((name) => [name, dataOf(drawnAll[name]())]));
  // What is the same as in the first one stands there once.
  const now: Record<string, unknown> = { done, ...Object.fromEntries(Object.entries(others).map(([name, one]) => [name, Object.fromEntries(Object.entries(one).filter(([key, value]) => JSON.stringify(value) !== JSON.stringify(done[key])))])) };
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  const { default: Scene, views } = await source('/src/ui/gallery/scenes/debrief.tsx');
  assert.deepEqual(views, names);
  for (const name of names) {
    const { page, end } = await openDebrief(drawnAll[name]());
    if (name === 'corrected') page.click(page.find('[data-press="fix.open"]'));
    const drawn = plain(page.find('.wl-app-shell'));
    end();
    const place = document.body.appendChild(document.createElement('div')), root = createRoot(place);
    act(() => root.render(createElement(Scene, { view: name })));
    assert.deepEqual(plain(place.querySelector('.wl-app-shell')!), drawn, name);
    act(() => root.unmount());
    place.remove();
  }
});
