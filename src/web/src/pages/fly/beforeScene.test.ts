// The gallery's scene of the page before a flight is the page itself: its data are the form's, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/fly/beforeScene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import type { StartDraft } from '../../startFields.ts';
import { beforeViews, beforeGets, PLACES, type BeforeView } from '../../testing/beforeViews.ts';
import { openBefore } from '../../testing/openBefore.ts';
import { act, close, createElement, createRoot, document, source } from '../../testing/dom.ts';
import { tick } from '../../testing/line.ts';

after(close);
// The page is opened moving, as the scene is; no frame comes here.
Object.assign(globalThis, { requestAnimationFrame: () => 0, cancelAnimationFrame: () => {}, ResizeObserver: class { observe() {} unobserve() {} disconnect() {} } });
const { useBefore } = await source('/src/pages/fly/useBefore.ts') as typeof import('./useBefore.ts');
const { stepWords, underStop } = await source('/src/pages/fly/steps.ts') as typeof import('./steps.ts');
const { StartContext } = await source('/src/startView.ts') as typeof import('../../startView.ts');
const { draftOf } = await source('/src/startFields.ts') as typeof import('../../startFields.ts');
const { aroundForm } = await source('/src/stage/formLine.ts') as typeof import('../../stage/formLine.ts');
const { eventTexts, footEvents, linkWords } = await source('/src/stage/events.ts') as typeof import('../../stage/events.ts');
const { lineText, linesOf } = await source('/src/stage/around.ts') as typeof import('../../stage/around.ts');
const { headOf } = await source('/src/stage/head.ts') as typeof import('../../stage/head.ts');
const { endsOf } = await source('/src/stage/light.ts') as typeof import('../../stage/light.ts');
const { skyAcross } = await source('/src/sky.ts') as typeof import('../../sky.ts');
const { skylineOf } = await source('/src/ui/lib/skyline.ts') as typeof import('../../ui/lib/skyline.ts');
const { places } = await source('/src/pages/registry.ts') as typeof import('../registry.ts');
const { default: Scene, views } = await source('/src/ui/gallery/scenes/before.tsx');
const file = new URL('../../../../../design-system/line/scenes/before.json', import.meta.url);
type Name = keyof typeof beforeViews;

/** What the page has worked out, taken from its own hook in a page that is open. */
async function dataOf(view: BeforeView) {
  const { page, actions, end } = await openBefore({ ...view, where: undefined, open: undefined, first: undefined, press: undefined }), s = view.snapshot, place = view.device ? 'device' : 'pc', gets = beforeGets(view);
  let held!: ReturnType<typeof useBefore>, draft: StartDraft = draftOf(s.offer);
  const root = createRoot(document.body.appendChild(document.createElement('div')));
  const Probe = () => { held = useBefore({ told: s as never, lost: false, place, actions }); return null; };
  const show = () => root.render(createElement(StartContext.Provider, { value: { draft, change: (next) => { draft = next(draft); show(); }, reads: { view: async () => structuredClone(view.lists!), profiles: async () => gets['/api/simbrief/profiles?']() as never, events: async () => gets['/api/events']() as never } } }, createElement(Probe)));
  act(show);
  for (let i = 0; i < 6; i++) await tick();
  if (view.where) { act(() => { held.where(view.where!); }); for (let i = 0; i < 4; i++) await tick(); }
  if (view.first) { act(() => held.first(view.first!)); await tick(); }
  if (view.press) { act(() => held.press(held.form.beside?.press === view.press ? held.form.beside! : { press: view.press!, text: '' })); await tick(); }
  const { form, fly, apps, names } = held, at = (code: string | null) => (code ? PLACES[code] as never : null), around = aroundForm({ s, fly, form, apps, ends: endsOf(s, at(form.from), at(form.to)), town: (code) => names(code).town });
  const small = (phone: boolean) => { const { steps, ...step } = underStop(around.steps, phone, form.sentence?.text)!; return { ...step, steps: steps.map(({ name, state }) => ({ name, state })), words: stepWords }; };
  const { callsign, from, to, free, meta, clock } = { ...headOf(s), ...around.head };
  const [over] = linesOf(s, { lost: false, place, page: 'start', scenario: fly.scenario });
  act(() => root.unmount());
  page.all('*');
  end();
  return JSON.parse(JSON.stringify({
    banner: over && { tone: over.tone, icon: over.icon, wire: over.wire, text: lineText(over), actions: over.actions.map((a) => ({ text: a.label, press: a.press })) },
    places, place, open: view.open ?? null, header: { callsign: callsign ?? undefined, from: from ?? undefined, to: to ?? undefined, free: free ?? undefined, meta: meta || undefined, clock }, net: around.net, form, recent: held.recent, activity: around.activity, steps: around.steps && { wide: small(false), phone: small(true) },
    line: around.picture.model, label: around.picture.label, list: around.picture.list, sky: around.heights && { dark: skyAcross('dark', around.heights), light: skyAcross('light', around.heights) }, between: around.between, link: linkWords(fly.events, fly.served, around.flight, eventTexts(form.lines)), events: footEvents(fly.events, around.flight, fly.identity?.name ?? null),
    airports: around.foot.map((a) => ({ ...a, drawing: skylineOf(a.icao).slice('sky-'.length) })),
  }).replace(/"(url|href)":"https:\/\//g, '"$1":"'));
}
const plain = (all: Element[]) => all.map((e) => e.outerHTML).join('').replace(/<\w+[^>]*>/g, (tag) => { const [name, ...rest] = tag.slice(1, -1).match(/[^\s="]+(="[^"]*")?/g)!; return `<${[name, ...rest.sort()].join(' ')}>`; }).replace(/ (id|for|aria-(labelledby|describedby|controls|activedescendant))="[^"]*"/g, '').replace(/url\(#[^)]*\)/g, 'url').replace(/<path d="M[^"]*"/g, '<path d="M"').split(/(?=<)/);

test('the scene has the data of the page, and draws what the page draws', async () => {
  const now = Object.fromEntries(await (async () => { const all: [string, unknown][] = []; for (const name of views as Name[]) all.push([name, await dataOf(beforeViews[name]())]); return all; })());
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  for (const view of views as Name[]) {
    const { page, end } = await openBefore(beforeViews[view](), { still: false }), parts = ['.wl-banner', '.wl-page-before__set', '.wl-page-before__line:not(:has([data-act]))', '.wl-app-shell__boxes > :not(.wl-page-before__under)', '.wl-app-shell__now', '.wl-app-shell__side', '.wl-app-shell__foot', '.wl-app-shell__below', '.wl-app-shell__free', '.wl-line__steps', '.wl-line-activity', '.wl-select-box__first', '.wl-select-box__option'];
    const taken = (root: ParentNode) => parts.map((p) => plain([...root.querySelectorAll(p)]).filter((x) => !x.includes('value="')));
    const drawn = taken(page.find('.wl-app-shell'));
    end();
    const place = document.body.appendChild(document.createElement('div')), root = createRoot(place);
    act(() => root.render(createElement(Scene, { view })));
    assert.deepEqual(taken(place), drawn, view);
    act(() => root.unmount());
    place.remove();
  }
});
