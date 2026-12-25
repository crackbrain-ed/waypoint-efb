// The gallery's scene of Look is the page's own group: its data are the stage's, in each theme, and both draw the same rows over the same veil.
//   UPDATE_SCENES=1 node --test src/pages/settings/lookScene.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import type { Theme } from '../../stage/behind.ts';
import { act, close, createElement, createRoot, document, source, window } from '../../testing/dom.ts';
import { lit, openLook, told, uuid } from '../../testing/look.ts';
import { LIGHT, lookViews, type LookView } from '../../testing/lookViews.ts';
import { core, tick } from '../../testing/settings.ts';
import { load, loadSetup } from '../../testing/snapshots.ts';

for (const name of ['addEventListener', 'removeEventListener'] as const) Object.assign(globalThis, { [name]: window[name].bind(window) });
/** A browser that can fade: here nobody tells it of a size, so nothing is drawn into the fade. */
Object.assign(globalThis, { ResizeObserver: class { observe() {} unobserve() {} disconnect() {} } });
after(() => { window.close(); return close(); });
const { placeLine } = await source('/src/stage/placeLine.ts') as typeof import('../../stage/placeLine.ts');
const { lookRows } = await source('/src/stage/setLook.ts') as typeof import('../../stage/setLook.ts');
const { LINE_AHEAD, MOST_SHOWN, PANEL, shownOf, showLimit, tintOf } = await source('/src/stage/behind.ts') as typeof import('../../stage/behind.ts');
const { skyAcross } = await source('/src/sky.ts') as typeof import('../../sky.ts');
const { shippedWallpapers } = await source('/src/components/Wallpaper.tsx') as typeof import('../../components/Wallpaper.tsx');
const { default: Scene, views } = await source('/src/ui/gallery/scenes/look.tsx');
const file = new URL('../../../../../design-system/line/scenes/look.json', import.meta.url), order = Object.keys(LIGHT);

function dataOf({ look, picture, device, says, reading = false, waits = [] }: LookView, theme: Theme) {
  const snapshot = told(load('start-empty'), look), base = loadSetup('done'), wallpaper = { picture: null, strength: 45, tint: 'theme' as const, plainInFlight: false, showAircraft: true, own: [], panelOpacity: 100, showTips: true, reduceMotion: false, ...look };
  const view = { ...base, callMe: device ? undefined : null, chartsButton: true, wallpaper }, ends = picture ? LIGHT[picture] : null, tint = tintOf(wallpaper.tint, theme);
  // The chosen picture is the gallery's one that stands for it, the others are its four in turn.
  const src = (id: string, i: number) => `{${id === wallpaper.picture ? picture : order[(i + 2) % 4]}}`;
  const day = skyAcross(theme, [90, 90, 90]);
  const rows = lookRows({ s: snapshot, view, catalogue: core(view).catalogue, where: device ? 'device' : 'pc', theme, choice: null, sky: day && { colors: [day.left, day.middle, day.right], ground: day.tone }, ends, fades: true, draft: {}, busy: null, reading,
    shipped: shippedWallpapers.map(({ id, name }, i) => ({ id, name, src: src(id, i) })), thumbs: Object.fromEntries(wallpaper.own.map((id, i) => [id, waits.includes(id) ? undefined : src(id, i)])) });
  const shown = shownOf(wallpaper.strength, MOST_SHOWN), limit = showLimit(ends, theme, tint), veil = Math.round(100 - shown) / 100, words = Math.round(100 - Math.min(shown, limit)) / 100;
  return { about: placeLine(snapshot, 'settings'), rows, behind: picture ? { picture, veil, words, fades: limit < MOST_SHOWN, tint } : null, boxes: picture && wallpaper.panelOpacity < 100 ? `rgba(${[...PANEL[theme], wallpaper.panelOpacity / 100].join(', ')})` : null, says: says ?? null };
}

test('the scene has the data of the page, and draws what the page draws', async () => {
  const now = JSON.parse(JSON.stringify(Object.fromEntries(Object.entries(lookViews).map(([name, view]) => [name, { dark: dataOf(view, 'dark'), light: dataOf(view, 'light') }]))));
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  assert.deepEqual(views, Object.keys(lookViews));
  const plain = (at: Element) => at.outerHTML.replace(/(<div class="wl-sky-ground")[^>]*>/g, '$1>').replace(/ (id|for|aria-(labelledby|describedby|controls))="[^"]*"/g, '').replace(/ src="[^"]*"/g, '').split(/(?=<)/);
  const veil = (at: Element) => { const sky = at.querySelector<HTMLElement>('.wl-sky-ground')!; return sky.querySelector('img') ? Number(sky.style.getPropertyValue('--wl-sky-ground-veil')).toFixed(2) + sky.querySelectorAll('.wl-sky-ground__fade').length : null; };
  for (const theme of ['dark', 'light'] as const) for (const [name, { look, picture, device, says, reading, waits }] of Object.entries(lookViews)) {
    // What only a press can bring is held by Look.test.ts; here it is the rest that must be the same.
    if (says || reading) continue;
    document.documentElement.setAttribute('data-wl-theme', theme);
    lit(picture ? { [look.own?.length ? uuid(Number(look.picture!.slice(4))) : look.picture!]: LIGHT[picture].slice(0, 2) as never } : {});
    const o = await openLook({ look, device, waits });
    await tick();
    const drawn = plain(o.page.find('.wl-page-settings .wl-row-group')), over = veil(o.page.app);
    o.end();
    const place = document.body.appendChild(document.createElement('div')), root = createRoot(place);
    act(() => root.render(createElement(Scene, { view: name })));
    assert.deepEqual(plain(place.querySelector('.wl-row-group')!), drawn, `${name}, ${theme}`);
    assert.equal(veil(place), over, `${name}, ${theme}`);
    act(() => root.unmount());
    place.remove();
  }
});

test('the gallery draws a picture behind the pages as the page does', () => {
  const scene = readFileSync(new URL('../../ui/gallery/scenes/behind.tsx', import.meta.url), 'utf8');
  // The busy one has white, and black but for a little.
  const ends = { bright: LIGHT.bright, dark: LIGHT.dark, busy: [[10, 14, 20], [255, 255, 255]] as [number, number, number][] };
  const whole = Object.entries(ends).flatMap(([name, light]) => (['dark', 'light'] as const).filter((theme) => showLimit(light, theme) === MOST_SHOWN).map((theme) => `${name}: '${theme}'`));
  assert.ok(scene.includes(`WHOLE: Record<string, string> = { ${whole.join(', ')} };`), whole.join());
  assert.match(scene, new RegExp(`MOST = ${MOST_SHOWN};`));
  assert.match(scene, new RegExp(`AHEAD = \\{ dark: ${LINE_AHEAD.dark}, light: ${LINE_AHEAD.light} \\}`));
});
