// The gallery's scenes of the stages are the page itself: their data are the stage model's, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/fly/stageScenes.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import type { Snapshot } from '../../state.ts';
import type { Modes } from '../../testing/footViews.ts';
import { stageViews } from '../../testing/stageViews.ts';
import { act, close, createElement, createRoot, document, source } from '../../testing/dom.ts';
import { openLine } from '../../testing/line.ts';

after(close);
const { stageModel } = await source('/src/stage/model.ts') as typeof import('../../stage/model.ts');
const { headOf } = await source('/src/stage/head.ts') as typeof import('../../stage/head.ts');
const { valueProps } = await source('/src/pages/stageParts.tsx') as typeof import('../stageParts.tsx');
const { skyAcross } = await source('/src/sky.ts') as typeof import('../../sky.ts');
const { lightOf } = await source('/src/stage/sky.ts') as typeof import('../../stage/sky.ts');
const { footOf } = await source('/src/stage/foot.ts') as typeof import('../../stage/foot.ts');
const { endsOf } = await source('/src/stage/light.ts') as typeof import('../../stage/light.ts');
const { COPIES } = await source('/src/pages/fly/Away.tsx') as typeof import('./Away.tsx');
const { underAircraft } = await source('/src/pages/fly/awaySteps.ts') as typeof import('./awaySteps.ts');
const { write } = await source('/src/wire/keep.ts') as typeof import('../../wire/keep.ts');
const { places } = await source('/src/pages/registry.ts') as typeof import('../registry.ts');

function dataOf([s, lost, modes = {}]: [Snapshot, boolean, Modes?]) {
  const m = stageModel(s, { lost });
  assert.ok(m.built);
  const { callsign, from, to, meta, clock } = headOf(s), props = m.values.map((v) => ({ lead: v.lead, p: { ...valueProps(v, s.now, lost), more: v.more.rows.length ? { press: 'more.value', open: false } : undefined } }));
  const { sentence, buttons, net: { state, text, short, stale }, picture, atc, calls, clear, ways } = m;
  // The address itself stays out of the design system.
  const goes = ({ text, press, href }: (typeof ways.menu)[number]) => ({ text, press, href: href ? '#' : undefined });
  const ends = endsOf(s, null, null), { heights, ...light } = lightOf(s, m.stage, m.line, ends), airports = footOf(s, m.stage, m.line, ends, { from: null, to: null }, { lost, top: m.values, modes }).map((a) => ({ ...a, drawing: 'airfield' }));
  return JSON.parse(JSON.stringify({
    title: m.list.title, places, header: { callsign: callsign ?? undefined, from, to, meta, clock, old: lost }, net: { state, text, short, old: stale || undefined, work: !stale },
    sentence: sentence && { tone: sentence.tone, icon: sentence.icon, words: sentence.text, second: sentence.second, tag: sentence.tag, share: sentence.share, work: !lost },
    lead: props.find((x) => x.lead)?.p, values: props.filter((x) => !x.lead).map((x) => x.p),
    ...(m.step && { act: m.step.act ?? undefined, steps: { wide: underAircraft(m.step, false), phone: underAircraft(m.step, true) }, moves: m.step.moves && { ...m.step.moves, work: m.step.work } }),
    buttons: (['filled', 'quiet', 'copies', 'link'] as const).flatMap((kind): object[] => { if (kind === 'copies') return m.step?.copies.length ? [{ kind: 'quiet', ...COPIES, opens: false }] : []; const b = buttons[kind]; return b ? [{ kind, icon: b.icon ?? undefined, label: b.label, press: b.press, disabled: b.disabled }] : []; }),
    atc: atc && { ...valueProps(atc.value, s.now, lost), more: { press: 'more.value', open: false } }, next: atc?.next ?? null, calls, clear: clear && { label: clear.label, press: clear.press, disabled: clear.disabled },
    outs: ways.outs.map(goes), menu: ways.menu.map((w) => ({ ...goes(w), icon: w.icon, outside: w.opens ?? undefined })),
    lists: Object.fromEntries([...m.values, ...(atc ? [atc.value] : [])].map((v) => [v.wire, v.more])), stops: m.stops, line: picture.model, label: picture.label, list: [...picture.list, ...(light.mark ? [light.mark.time] : [])],
    around: { sky: { dark: skyAcross('dark', heights), light: skyAcross('light', heights) }, light, ground: m.stage === 'prepare', airports, modes },
  }));
}

for (const [scene, told] of Object.entries(stageViews)) test(`${scene}: the scene has the data of the page, and draws what the page draws`, async () => {
  const file = new URL(`../../../../../design-system/line/scenes/${scene}.json`, import.meta.url);
  const now = Object.fromEntries(Object.entries(told).map(([view, make]) => [view, dataOf(make())]));
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  const { default: Scene, views } = await source(`/src/ui/gallery/scenes/${scene}.tsx`);
  assert.deepEqual(views, Object.keys(told));
  // Each mark has names of its own, and the page draws the type's own aircraft, on its own wheels, where the scene has one for all.
  const plain = (shell: Element) => {
    const copy = shell.cloneNode(true) as Element, aircraft = copy.querySelector('.wl-aircraft');
    aircraft?.replaceChildren();
    // "More" is no part of the stage: LineApp gives it to every head and bar, and the scene around draws it.
    for (const more of copy.querySelectorAll('.wl-header__more, .wl-nav-rail__more')) more.remove();
    aircraft?.setAttribute('transform', aircraft.getAttribute('transform')!.replace(/ scale.*/, '').replace(/(translate\(\S+) \S+\)/, '$1)'));
    // Where a warning starts depends on the nose of the drawing.
    for (const path of copy.querySelectorAll(':is([data-kind="turbulence"], [data-kind="storms"]) path')) path.removeAttribute('d');
    // The page stands still here, the scene moves.
    for (const arrow of copy.querySelectorAll('.wl-wind-arrow, .wl-conditions')) { arrow.removeAttribute('data-move'); arrow.removeAttribute('style'); }
    for (const link of copy.querySelectorAll('a[href]')) link.setAttribute('href', 'https://example.test/');
    return copy.outerHTML.replace(/(id="|url\(#)[^")]*/g, '$1').split(/(?=<)/);
  };
  for (const [view, make] of Object.entries(told)) {
    const [snapshot, lost, modes]: [Snapshot, boolean, Modes?] = make();
    write('weatherFrom', modes?.from ?? null);
    write('weatherTo', modes?.to ?? null);
    const { page, end } = await openLine(snapshot, { lost });
    const drawn = plain(page.find('.wl-app-shell'));
    end();
    const place = document.body.appendChild(document.createElement('div')), root = createRoot(place);
    act(() => root.render(createElement(Scene, { view })));
    assert.deepEqual(plain(place.querySelector('.wl-app-shell')!), drawn, view);
    act(() => root.unmount());
  }
});
