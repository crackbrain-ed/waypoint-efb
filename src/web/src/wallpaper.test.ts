import { openAccount, openFlows } from './testing/flows.ts';
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { CoreError, type LockState, type SetupPost } from './answer.ts';
import type { SetupView, Snapshot, Wallpaper, WallpaperTint } from './state.ts';
import type { Phase } from './wallpaperAircraft.ts';
import { act, close, createElement, createRoot, render, source, window, type Options, type Page } from './testing/dom.ts';
import { appNames, closingNames, load, loadDebrief, loadInsights, loadSetup, names, pegasusNames, planNames, setupNames, startNames, startingNames, vamsysNames, vatsimNames } from './testing/snapshots.ts';

after(close);
const tick = () => act(async () => {});
const read = (path: string) => readFileSync(new URL(path, import.meta.url), 'utf8');
const bare = (text: string) => text.replace(/\/\*[\s\S]*?\*\//g, '');
const app = bare(read('./app.css'));
const css = bare(read('../../../design-system/components.css')) + app + bare(read('./fly.css')) + bare(read('../../../design-system/flight.css'));

const shipped = ['dusk-city', 'above-the-clouds', 'night-approach', 'stars-at-cruise', 'golden-coast', 'chart-lines', 'winter-dawn', 'spring-hills', 'summer-coast', 'autumn-hills'];
const tints: WallpaperTint[] = ['theme', 'blue', 'green', 'amber', 'violet'];
const picked: Wallpaper = { id: 'dusk-city', own: false, strength: 45, tint: 'theme', showAircraft: true };
const OWN = '0123456789abcdef0123456789abcdef';
const own: Wallpaper = { id: OWN, own: true, strength: 30, tint: 'blue', showAircraft: true };

/** Given no second argument, the picked one; given undefined, none. */
const withWall = (snapshot: Snapshot, ...rest: [Wallpaper?]): Snapshot => ({ ...snapshot, wallpaper: rest.length ? rest[0] : picked });
const setupWith = (over: Partial<SetupView['wallpaper']> = {}, version?: string): SetupView => {
  const view = loadSetup('connections');
  return { ...view, version: version ?? view.version, wallpaper: { picture: 'dusk-city', strength: 45, tint: 'theme', plainInFlight: false, showAircraft: true, own: [], panelOpacity: 100, showTips: true, reduceMotion: false, ...over } };
};
const jpeg = async () => new Blob(['example'], { type: 'image/jpeg' });
const locked = (wallpaper?: Wallpaper): LockState => ({ locked: true, pinSet: true, waitSeconds: 0, asksWaiting: 0, wallpaper });

const layer = (page: Page) => (page.app.nextElementSibling as HTMLElement | null);
const image = (page: Page) => layer(page)?.querySelector('img')?.getAttribute('src');
const opacity = (page: Page) => layer(page)!.querySelector<HTMLElement>('.wp-wallpaper__tint')!.style.opacity;
const nav = (page: Page, name: string) => page.click(page.all('.wp-nav-rail__item').find((a) => a.textContent === name)!);

/** Every page of the app, one at a time. */
async function everyPage(wallpaper: Wallpaper | undefined, check: (page: Page, name: string) => void) {
  const options: Options = {
    setup: setupWith({ own: [OWN] }), wallpaper: jpeg, wallpaperThumb: jpeg,
    insights: async () => loadInsights('full'), debrief: async () => loadDebrief('example'),
  };
  for (const name of [...names, ...startNames, ...planNames, ...vatsimNames, ...vamsysNames, ...closingNames, ...pegasusNames, ...startingNames, ...appNames]) {
    const page = render(withWall(load(name), wallpaper), options);
    check(page, name);
    page.unmount();
  }
  for (const file of ['example', 'cant-tell', 'example-plan', 'example-vatsim', 'scored', 'first'] as const) {
    const page = render(withWall(load('on-stand'), wallpaper), { ...options, debrief: async () => loadDebrief(file) });
    page.click(page.button('Open the debrief'));
    await tick();
    check(page, `debrief ${file}`);
    page.unmount();
  }
  for (const file of ['none', 'one', 'four', 'full'] as const) {
    const page = render(withWall(load('start-recent'), wallpaper), { ...options, insights: async () => loadInsights(file) });
    nav(page, 'Logbook');
    await tick();
    check(page, `logbook ${file}`);
    for (const tab of page.all('.wp-tab').map((t) => t.textContent!)) {
      page.click(page.all('.wp-tab').find((t) => t.textContent === tab)!);
      await tick();
      check(page, `insights ${file} ${tab}`);
    }
    page.unmount();
  }
  const settingsPage = render(withWall(load('start-recent'), wallpaper), options);
  nav(settingsPage, 'Settings');
  await tick();
  for (const tab of settingsPage.all('.wp-tab').map((t) => t.textContent!)) {
    settingsPage.click(settingsPage.all('.wp-tab').find((t) => t.textContent === tab)!);
    await tick();
    check(settingsPage, `Settings ${tab}`);
  }
  settingsPage.unmount();
  const flows = render(withWall(load('start-recent'), wallpaper), { ...options, setup: loadSetup('connections') });
  await openFlows(flows);
  check(flows, 'Flows');
  for (const name of ['SimBrief', 'vAMSYS', 'VATSIM'] as const) {
    await openAccount(flows, name);
    check(flows, `${name} account`);
  }
  await openFlows(flows);
  flows.click(flows.button('Add an app'));
  await tick();
  check(flows, 'Flows apps');
  flows.unmount();
  for (const file of setupNames) {
    const first = withWall(load('start-empty'), wallpaper);
    first.setup = { ...first.setup, stored: false };
    const page = render(first, { ...options, setup: loadSetup(file) });
    await tick();
    check(page, `first run ${file}`);
    for (let step = 0; step < 6; step++) {
      const next = page.all('button').find((b) => ['Set up', 'Continue', 'Skip'].includes(b.textContent!.trim()) && !(b as HTMLButtonElement).disabled);
      if (!next) break;
      page.click(next);
      await tick();
      check(page, `first run ${file} step ${step + 1}`);
    }
    page.unmount();
  }
  const lock = render(withWall(load('climb'), wallpaper), { ...options, lock: locked(wallpaper) });
  check(lock, 'lock');
  lock.unmount();
}

test('W1: with no picture chosen there is no layer on any page', async () => {
  let count = 0;
  await everyPage(undefined, (page, name) => {
    count++;
    assert.equal(layer(page)?.className, undefined, name);
  });
  assert.ok(count > 100);
});

test('W2: each shipped picture is drawn by its own image with the tint over it', () => {
  const seen = new Set<string>();
  for (const id of shipped) {
    const page = render(withWall(load('start-empty'), { id, own: false, strength: 60, tint: 'amber', showAircraft: true }));
    const wall = layer(page)!;
    assert.equal(wall.className, 'wp-wallpaper');
    assert.equal(wall.getAttribute('aria-hidden'), 'true');
    assert.equal(wall.querySelector('img')!.getAttribute('alt'), '');
    assert.match(image(page)!, new RegExp(`${id}[^/]*\\.svg`));
    assert.equal(wall.lastElementChild!.getAttribute('data-tint'), 'amber');
    assert.equal(opacity(page), '0.6');
    seen.add(image(page)!);
    page.unmount();
  }
  assert.equal(seen.size, 10);
  assert.match(app, /\.wp-wallpaper \{[^}]*position: fixed;[^}]*inset: 0;[^}]*z-index: -1;[^}]*pointer-events: none;/);
  assert.match(app, /\.wp-wallpaper > img \{[^}]*width: 100%;[^}]*height: 100%;[^}]*object-fit: cover;/);
  const rules = [...app.matchAll(/[^{}]*wp-wallpaper[^{}]*\{[^}]*\}/g)].map((m) => m[0]).filter((r) => !/wp-wallpaper__aircraft/.test(r)).join('');
  assert.doesNotMatch(rules, /transition|animation/);
});

test('W2b: only the aircraft fades, over the scene token, which is 300 ms and 0 under reduced motion', () => {
  assert.match(app, /\.wp-wallpaper__aircraft \{[^}]*animation: wp-wallpaper-arrive var\(--duration-scene\)/);
  assert.match(app, /\.wp-wallpaper__aircraft--under \{[^}]*animation: none/);
  assert.doesNotMatch(app, /transition/);
  const tokens = bare(read('../../../design-system/tokens.css'));
  assert.match(tokens, /--p-duration-300: 300ms;/);
  assert.match(tokens, /--duration-scene: var\(--p-duration-300\);/);
  assert.match(tokens.slice(tokens.indexOf('prefers-reduced-motion')), /--duration-scene: var\(--p-duration-0\);/);
});

/** The classes that stand solid on the picture: their own background, in the design or by a strip rule here. */
const solid = [
  'wp-card', 'wp-panel', 'wp-coach', 'wp-nav-rail', 'wp-flight-header', 'wp-action-bar', 'wp-banner', 'wp-toast', 'wp-now-band', 'wp-profile', 'wp-loading',
  'wp-wizard__actions', 'wp-app__side', 'wp-menu', 'wp-popover', 'wp-dialog', 'wp-flow-pick', 'wp-ahead', 'wp-run', 'wp-plan', 'wp-differ',
  'wp-briefing', 'wp-city-card', 'wp-conn-group', 'wp-tile', 'wp-flow-check', 'wp-setup-ids', 'wp-flow-item', 'wp-aircraft-pick', 'wp-list-row--boxed', 'wp-segmented', 'wp-sheet',
  'ol-box', 'ol-band', 'ol-ask', 'ol-open', 'fx-pass', 'fx-find', 'fx-rows', 'fx-acpick', 'fx-plan__card', 'fx-card', 'fx-connect', 'fx-recent', 'fx-how__panel', 'fx-strip',
];
const strips = [
  'wp-start__head', 'wp-connections__head', 'wp-page__head', 'ix-head', 'ix-crumb', 'wp-page__sub', 'wp-settings__nav', 'wp-settings__head', 'wp-page__lead', 'wp-also-group', 'wp-also', 'wp-flow-steps',
  'wp-wizard__head', 'wp-wizard__column', 'wp-stats',
  'fx-group__head', 'fx-how__head', 'fx-here', 'fx-or',
];

test('W3: no text stands straight on the picture', async () => {
  const bareText = new Map<string, string>();
  await everyPage(picked, (page, name) => {
    assert.equal(layer(page)?.className, 'wp-wallpaper', name);
    const walker = window.document.createTreeWalker(page.app, window.NodeFilter.SHOW_TEXT);
    for (let node = walker.nextNode(); node; node = walker.nextNode()) {
      const element = node.parentElement!;
      if (!node.textContent!.trim() || element.closest('[hidden], .wp-visually-hidden, svg, style')) continue;
      let at: Element | null = element;
      while (at && at !== page.app && ![...solid, ...strips].some((c) => at!.classList.contains(c))) at = at.parentElement;
      if (!at || at === page.app) bareText.set(`${element.tagName}.${element.className} in ${element.parentElement!.className}`, `${name}: ${node.textContent!.trim()}`);
    }
  });
  assert.deepEqual([...bareText].map((b) => b.join(' | ')), []);
  for (const name of solid) {
    assert.match(css, new RegExp(`\\.${name}(?![\\w-])[^{}]*\\{[^}]*background(-color)?:\\s*(?!transparent|none)[^;}]`), `${name} has a background`);
  }
  for (const name of strips) {
    assert.match(app, new RegExp(`:has\\(\\+ \\.wp-wallpaper\\)[^,{]* \\.${name}(?![\\w-])`), `${name} has a strip`);
  }
  // The one panel the design makes see-through.
  assert.match(css, /\.wp-panel\[data-state="unknown"\] \{[^}]*background: transparent/);
  assert.match(app, /:has\(\+ \.wp-wallpaper\) \.wp-panel\[data-state='unknown'\] \{\s*background: var\(--color-surface-card\);\s*\}/);
  assert.match(app, /\.wp-app:has\(\+ \.wp-wallpaper\),\s*\.wp-wizard:has\(\+ \.wp-wallpaper\) \{\s*background: transparent;/);
});

/** Settings, open, with what the core holds and what each post answers. */
async function settings(view: SetupView = setupWith(), options: Options = {}, snapshot = withWall(load('start-empty'))) {
  const page = render(snapshot, { setup: view, wallpaper: jpeg, wallpaperThumb: jpeg, ...options });
  nav(page, 'Settings');
  await tick();
  return page;
}

const card = (page: Page) => page.find('section[aria-label="Wallpaper"]');
const thumbs = (page: Page) => [...card(page).querySelectorAll<HTMLButtonElement>('.wp-wall__thumb')];
const nameOf = (button: Element) => button.querySelector('.wp-wall__name')!.textContent;

test('W4: Settings lists None, the ten, the own ones and Add; one is pressed; a press posts it', async () => {
  const page = await settings(setupWith({ own: [OWN] }));
  assert.deepEqual(thumbs(page).map(nameOf), ['None', 'Dusk over the city', 'Above the clouds', 'Night approach', 'Stars at cruise',
    'Golden coast', 'Chart lines', 'Winter dawn', 'Spring hills', 'Summer coast', 'Autumn hills', 'Your picture 1', 'Add your own']);
  const pressed = thumbs(page).filter((t) => t.getAttribute('aria-pressed') === 'true');
  assert.deepEqual(pressed.map(nameOf), ['Dusk over the city']);
  assert.equal(card(page).querySelectorAll('.wp-wall__check').length, 1);
  assert.ok(pressed[0].querySelector('.wp-wall__check'));
  page.click(thumbs(page)[5]);
  await tick();
  page.click(thumbs(page)[0]);
  await tick();
  page.click(page.button('Remove Your picture 1'));
  await tick();
  assert.deepEqual(page.setupPosts, [
    ['wallpaper', { picture: 'golden-coast' }], ['wallpaper', { picture: 'none' }], ['wallpapers/remove', { id: OWN }],
  ]);
  page.unmount();
});

test('W4: with no picture there is no tint, panels slider or flight switch; Show tips, Reduce movement and the Charts button stay', async () => {
  const page = await settings(setupWith({ picture: null }), {}, load('start-empty'));
  assert.equal(card(page).querySelector('input[type="range"]'), null);
  assert.deepEqual([...card(page).querySelectorAll('.wp-list-row__title')].map((t) => t.textContent), ['Show tips', 'Reduce movement', 'Show the Charts button']);
  assert.deepEqual(thumbs(page).filter((t) => t.getAttribute('aria-pressed') === 'true').map(nameOf), ['None']);
  page.unmount();
});

test('W5: every thumbnail is a button with its name, at least 160 px wide', async () => {
  const page = await settings(setupWith({ own: [OWN] }));
  for (const thumb of thumbs(page)) {
    assert.equal(thumb.tagName, 'BUTTON');
    assert.equal(thumb.getAttribute('type'), 'button');
    assert.ok(nameOf(thumb));
    assert.equal(thumb.tabIndex, 0);
    assert.equal(thumb.parentElement!.closest('button'), null);
  }
  assert.match(app, /\.wp-wall__grid \{[^}]*minmax\(160px, 1fr\)/);
  assert.match(app, /\.wp-wall__picture \{[^}]*aspect-ratio: 16 \/ 10;/);
  page.unmount();
});

test('W6: each tint has its dark and its own pale value; Theme is the app background', () => {
  const dark = { blue: '#12315c', green: '#123f3a', amber: '#4a2a12', violet: '#3b1f4d' };
  const light = { blue: '#d6e4f7', green: '#d3ebe4', amber: '#f6e3cd', violet: '#e7d9f1' };
  assert.match(app, /\.wp-wallpaper__tint \{[^}]*background: var\(--color-bg-app\);/);
  for (const tint of tints.slice(1) as (keyof typeof dark)[]) {
    assert.ok(app.includes(`.wp-wallpaper__tint[data-tint='${tint}'] {\n  background: light-dark(${light[tint]}, ${dark[tint]});`), tint);
  }
});

function slide(page: Page, value: number) {
  const input = page.find<HTMLInputElement>('input[type="range"]');
  const set = Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!;
  act(() => {
    set.call(input, String(value));
    input.dispatchEvent(new window.Event('input', { bubbles: true }));
  });
}
const release = async (page: Page) => {
  await act(async () => { page.find('input[type="range"]').dispatchEvent(new window.Event('change', { bubbles: true })); });
};

/** A core whose answers are held until they are asked for. */
function held() {
  const waiting: { post: SetupPost; version: string; answer: (view: SetupView) => Promise<void>; refuse: (e: Error) => Promise<void> }[] = [];
  const postSetup = (post: SetupPost, version: string) => new Promise<SetupView>((resolve, reject) => {
    waiting.push({ post, version, answer: async (view) => { await act(async () => resolve(view)); }, refuse: async (e) => { await act(async () => reject(e)); } });
  });
  return { waiting, postSetup };
}

test('W7: the slider moves the layer at once and posts once, on release', async () => {
  const { waiting, postSetup } = held();
  const snapshot = withWall(load('start-empty'));
  const page = await settings(setupWith(), { postSetup }, snapshot);
  const slider = page.find<HTMLInputElement>('input[type="range"]');
  assert.deepEqual([slider.min, slider.max, slider.step, slider.value], ['0', '90', '1', '45']);
  slide(page, 60);
  slide(page, 70);
  assert.equal(opacity(page), '0.7');
  assert.equal(page.text('.wp-wall__value'), '70 %');
  assert.equal(page.setupPosts.length, 0);
  await release(page);
  assert.deepEqual(page.setupPosts, [['wallpaper', { strength: 70 }]]);
  assert.equal(slider.disabled, false);

  // A drag during the save: the snapshot of the earlier one does not move the layer back.
  slide(page, 20);
  page.update(withWall(snapshot, { ...picked, strength: 70 }));
  assert.equal(opacity(page), '0.2');
  // Released during the save: posted afterwards, with the new version.
  await release(page);
  assert.equal(page.setupPosts.length, 1);
  await waiting[0].answer(setupWith({ strength: 70 }, 'second'));
  assert.deepEqual(page.setupPosts.map((p) => p[1]), [{ strength: 70 }, { strength: 20 }]);
  assert.equal(page.setupVersions[1], 'second');
  await waiting[1].answer(setupWith({ strength: 20 }, 'third'));
  assert.equal(opacity(page), '0.2');
  page.update(withWall(snapshot, { ...picked, strength: 20 }));
  // The preview is over: the layer follows the core again.
  page.update(withWall(snapshot, { ...picked, strength: 55 }));
  assert.equal(opacity(page), '0.55');
  page.unmount();
});

test('W7: a refusal drops the marked value and goes back to the stored one; leaving Settings ends the preview', async () => {
  const { waiting, postSetup } = held();
  const page = await settings(setupWith(), { postSetup });
  slide(page, 80);
  await release(page);
  slide(page, 85);
  await release(page);
  await waiting[0].refuse(new CoreError('Your setup has changed.', 409, 'setup-changed'));
  await tick();
  assert.equal(opacity(page), '0.45');
  assert.equal(page.find<HTMLInputElement>('input[type="range"]').value, '45');
  assert.equal(page.setupPosts.length, 1);
  slide(page, 10);
  assert.equal(opacity(page), '0.1');
  nav(page, 'Flows');
  await tick();
  assert.equal(opacity(page), '0.45');
  page.unmount();
});

test('W7: the colours are five buttons, and a press posts the one', async () => {
  const page = await settings();
  const colours = [...card(page).querySelectorAll<HTMLElement>('.wp-segmented [role="radio"]')];
  assert.deepEqual(colours.map((c) => c.textContent), ['Theme', 'Blue', 'Green', 'Amber', 'Violet']);
  assert.deepEqual(colours.map((c) => c.getAttribute('aria-checked')), ['true', 'false', 'false', 'false', 'false']);
  page.click(colours[3]);
  await tick();
  page.click(page.button('Plain background in flight'));
  await tick();
  assert.deepEqual(page.setupPosts, [['wallpaper', { tint: 'amber' }], ['wallpaper', { plainInFlight: true }]]);
  page.unmount();
});

/** A browser that decodes and writes pictures, as jsdom can't. */
async function pictures(run: (drawn: { width: number; height: number }[]) => Promise<void>) {
  const drawn: { width: number; height: number }[] = [];
  const canvas = window.HTMLCanvasElement.prototype as unknown as Record<string, unknown>;
  const before = { getContext: canvas.getContext, toBlob: canvas.toBlob };
  canvas.getContext = () => ({ fillRect: () => {}, drawImage: () => {}, fillStyle: '' });
  canvas.toBlob = function toBlob(this: HTMLCanvasElement, done: (blob: Blob) => void, type: string) {
    drawn.push({ width: this.width, height: this.height });
    done(new Blob(['written'], { type }));
  };
  Object.assign(globalThis, {
    createImageBitmap: async (file: File) => {
      if (file.name.startsWith('broken')) throw new Error('no');
      return { width: 4000, height: 3000, close: () => {} };
    },
  });
  try { await run(drawn); } finally {
    Object.assign(canvas, before);
    delete (globalThis as Record<string, unknown>).createImageBitmap;
  }
}

async function pick(page: Page, name: string, type: string, size = 10) {
  const input = page.find<HTMLInputElement>('input[type="file"]');
  const file = new window.File(['x'], name, { type });
  Object.defineProperty(file, 'size', { value: size });
  Object.defineProperty(input, 'files', { value: [file], configurable: true });
  await act(async () => { input.dispatchEvent(new window.Event('change', { bubbles: true })); });
  await tick();
}

test('W8: a file that will not do is refused with its words and nothing is posted', () => pictures(async () => {
  const page = await settings();
  assert.equal(page.find<HTMLInputElement>('input[type="file"]').accept, 'image/jpeg,image/png,image/webp');
  for (const [name, type, size, words] of [
    ['a.gif', 'image/gif', 10, 'Pick a JPG, PNG or WebP picture.'],
    ['b.jpg', 'image/jpeg', 20 * 1024 * 1024 + 1, 'The picture is too large: 20 MB at most.'],
    ['broken.png', 'image/png', 10, 'That file is not a picture wayPoint can use.'],
  ] as const) {
    await pick(page, name, type, size);
    assert.equal(page.text('.wp-wall__refused'), words);
  }
  assert.equal(page.setupPosts.length, 0);
  page.unmount();
}));

test('W8: a good file posts two JPEG blobs', () => pictures(async (drawn) => {
  const page = await settings();
  await pick(page, 'holiday.webp', 'image/webp');
  assert.equal(page.setupPosts.length, 1);
  const [step, body] = page.setupPosts[0] as ['wallpapers/add', { picture: Blob; thumb: Blob }];
  assert.equal(step, 'wallpapers/add');
  assert.deepEqual([body.picture.type, body.thumb.type], ['image/jpeg', 'image/jpeg']);
  assert.deepEqual(drawn, [{ width: 2560, height: 1920 }, { width: 400, height: 300 }]);
  assert.equal(card(page).querySelector('.wp-wall__refused'), null);
  page.unmount();
}));

test('W8: fit never enlarges, and six pictures disable Add', async () => {
  const { fit } = await source('/src/wallpaperFile.ts');
  assert.deepEqual(fit(800, 600), { width: 800, height: 600 });
  assert.deepEqual(fit(5120, 2880), { width: 2560, height: 1440 });
  assert.deepEqual(fit(1000, 16384), { width: 500, height: 8192 });
  const six = [...'abcdef'].map((c) => c.repeat(32));
  const page = await settings(setupWith({ own: six }));
  assert.equal(thumbs(page).at(-1)!.disabled, true);
  assert.match(card(page).textContent!, /You have six pictures\. Remove one to add another\./);
  assert.deepEqual(thumbs(page).slice(11, 17).map(nameOf), [1, 2, 3, 4, 5, 6].map((n) => `Your picture ${n}`));
  page.unmount();
});

test('W8: an add is sent as a form with the two fixed names and no type of its own', async () => {
  const { postSetup } = await source('/src/answer.ts');
  const sent: [string, RequestInit][] = [];
  const before = globalThis.fetch;
  globalThis.fetch = (async (url: string, init: RequestInit) => { sent.push([url, init]); return Response.json({}); }) as typeof fetch;
  try {
    await postSetup('v', 'wallpapers/add', { picture: await jpeg(), thumb: await jpeg() });
  } finally { globalThis.fetch = before; }
  const [url, init] = sent[0];
  assert.equal(url, '/api/setup/wallpapers/add');
  assert.equal(init.method, 'POST');
  assert.equal((init.headers as Record<string, string> | undefined)?.['Content-Type'], undefined);
  const form = init.body as FormData;
  assert.deepEqual([...form.keys()], ['picture', 'thumb']);
  assert.deepEqual([(form.get('picture') as File).name, (form.get('thumb') as File).name], ['picture.jpg', 'thumb.jpg']);
});

test('W9: while the flight hides the picture no page draws it, and Settings says why', async () => {
  const hidden = await settings(setupWith({ plainInFlight: true }), {}, load('climb'));
  assert.equal(layer(hidden), null);
  assert.match(card(hidden).textContent!, /Plain now: your flight is between off blocks and on blocks\./);
  hidden.update(withWall(load('on-stand')));
  assert.ok(layer(hidden));
  assert.doesNotMatch(card(hidden).textContent!, /Plain now/);
  hidden.unmount();
});

test('W10: a locked page shows a shipped picture and never an own one', async () => {
  const page = render(null, { lock: locked(picked), wallpaper: jpeg });
  assert.match(image(page)!, /dusk-city/);
  page.update(null, false, locked(own));
  await tick();
  assert.equal(layer(page), null);
  assert.deepEqual(page.wallpapersAsked, []);
  // Before the first snapshot after an unlock the picture the lock told stays.
  page.update(null, false, { ...locked(picked), locked: false });
  assert.match(image(page)!, /dusk-city/);
  page.unmount();
});

test('W10: an own picture is fetched with the token, and locking lets go of its address', async () => {
  const revoked: string[] = [];
  const revoke = URL.revokeObjectURL;
  URL.revokeObjectURL = (url: string) => { revoked.push(url); revoke(url); };
  try {
    const page = render(withWall(load('start-empty'), own), { wallpaper: jpeg });
    assert.equal(layer(page), null);
    await tick();
    const address = image(page)!;
    assert.match(address, /^blob:/);
    assert.equal(opacity(page), '0.3');
    assert.deepEqual(page.wallpapersAsked, [OWN]);
    page.update(null, false, locked());
    await tick();
    assert.equal(layer(page), null);
    assert.deepEqual(revoked, [address]);
    page.unmount();
  } finally { URL.revokeObjectURL = revoke; }
});

test('W10: a picture that does not load leaves the plain background', async () => {
  const page = render(withWall(load('start-empty'), own), { wallpaper: async () => null });
  await tick();
  assert.equal(layer(page), null);
  page.unmount();
});

test('W11: the shipped pictures hold no script or outside address, and the page only shows them in an img', () => {
  const aircraft = readdirSync(new URL('../../../design-system/wallpapers/aircraft/', import.meta.url)).filter((f) => f.endsWith('.svg'));
  for (const id of [...shipped.map((s) => `${s}.svg`), ...aircraft.map((f) => `aircraft/${f}`)]) {
    const svg = read(`../../../design-system/wallpapers/${id}`);
    assert.doesNotMatch(svg, /<script|\son\w+\s*=|href\s*=\s*["'](?!#)/i, id);
  }
  const source = read('./components/Wallpaper.tsx');
  assert.doesNotMatch(source, /<object|<iframe|<embed|dangerouslySetInnerHTML|\?raw/);
});

// The booked aircraft on the wallpaper.
const summer: Wallpaper = { id: 'summer-coast', own: false, strength: 45, tint: 'theme', showAircraft: true };
const booked = (name: 'plan-approach' | 'plan-climb' | 'on-stand', type: string | null = 'B789'): Snapshot => {
  const snap = load(name);
  return { ...snap, flight: { ...snap.flight!, values: { ...snap.flight!.values!, aircraftType: { value: type, source: 'pilot', reason: null } } } };
};
const planes = (page: Page) => [...(layer(page)?.querySelectorAll<HTMLImageElement>('.wp-wallpaper__aircraft') ?? [])];
const settle = async (page: Page, done: () => boolean) => {
  for (let i = 0; i < 100 && !done(); i++) await act(() => new Promise<void>((r) => setTimeout(r, 10)));
  void page;
};
const composed = async (id: string, code: string, phase: Phase | undefined) => {
  const art = await source('/src/wallpaperArt.ts');
  const { resolve, place, sceneDataUrl } = await source('/src/wallpaperAircraft.ts');
  const aircraft = resolve(code, art.types);
  const slot = art.slots[id];
  return sceneDataUrl(place({ scene: await art.sceneText(id), slot, aircraft, drawing: await art.drawingText(aircraft[slot.view === 'plan' ? 'plan' : 'side'].file), phase }));
};

test('W12a: with no flight there is no aircraft', async () => {
  const page = render(withWall(load('start-empty'), summer));
  await settle(page, () => false);
  assert.equal(planes(page).length, 0);
  page.unmount();
});

test('W12b: a booked flight draws its type in the stage\'s attitude, between the scene and the tint', async () => {
  const page = render(withWall(booked('plan-approach'), summer));
  await settle(page, () => planes(page).length > 0);
  const want = await composed('summer-coast', 'B789', 'approach');
  assert.equal(planes(page).length, 1);
  assert.equal(planes(page)[0].getAttribute('src'), want);
  assert.match(decodeURIComponent(want), /id="gear"/);
  assert.doesNotMatch(decodeURIComponent(want), /id="gear"[^>]*display="none"/);
  const wall = layer(page)!;
  assert.ok(wall.firstElementChild!.getAttribute('src')!.includes('summer-coast'));
  assert.equal(wall.lastElementChild!.className, 'wp-wallpaper__tint');
  page.update(withWall(booked('plan-climb'), summer));
  await settle(page, () => planes(page).length === 2);
  assert.equal(planes(page).at(-1)!.getAttribute('src'), await composed('summer-coast', 'B789', 'climb'));
  assert.ok(planes(page)[0].className.includes('--under'));
  page.unmount();
});

test('W12c: an own picture never carries an aircraft', async () => {
  const page = render(withWall(booked('plan-climb'), own), { wallpaper: jpeg });
  await settle(page, () => false);
  assert.equal(planes(page).length, 0);
  page.unmount();
});

test('W12d: a type changed during a load leaves only the last one', async () => {
  const page = render(withWall(booked('plan-climb', 'B789'), summer));
  page.update(withWall(booked('plan-climb', 'A333'), summer));
  await settle(page, () => planes(page).length > 0);
  await settle(page, () => false);
  const shown = planes(page).filter((p) => !p.className.includes('--under'));
  assert.equal(shown.length, 1);
  assert.equal(shown[0].getAttribute('src'), await composed('summer-coast', 'A333', 'climb'));
  page.unmount();
});

test('W12e: a load that settles after a newer one is dropped, and a scene change drops the old composite', async () => {
  const { Wallpaper: Component } = await source('/src/components/Wallpaper.tsx');
  const host = document.body.appendChild(document.createElement('div'));
  const root = createRoot(host);
  const waiting: Record<string, (v: { key: string; url: string } | null) => void> = {};
  const composer = (id: string, code: string) => new Promise<{ key: string; url: string } | null>((r) => { waiting[`${id}|${code}`] = r; });
  const show = (id: string, code: string) => act(async () => {
    root.render(createElement(Component, { shown: { id, own: false, strength: 45, tint: 'theme', showAircraft: true }, aircraft: { code }, composer }));
  });
  const urls = () => [...host.querySelectorAll<HTMLImageElement>('.wp-wallpaper__aircraft')].map((p) => `${p.className.includes('--under') ? 'under:' : ''}${p.getAttribute('src')}`);
  await show('summer-coast', 'B789');
  await show('summer-coast', 'A333');
  await act(async () => { waiting['summer-coast|A333']({ key: 'summer-coast|A333|slot', url: 'data:new' }); });
  await act(async () => { waiting['summer-coast|B789']({ key: 'summer-coast|B789|slot', url: 'data:old' }); });
  assert.deepEqual(urls(), ['data:new']);
  await show('winter-dawn', 'A333');
  assert.deepEqual(urls(), []);
  await act(async () => root.unmount());
  host.remove();
});

test('W13: with the setting off there is no aircraft', async () => {
  const page = render(withWall(booked('plan-climb'), { ...summer, showAircraft: false }));
  await settle(page, () => false);
  assert.equal(planes(page).length, 0);
  page.unmount();
});

test('W9b: with no picture shown in flight there is no layer and no aircraft', async () => {
  const page = render(withWall(booked('plan-climb'), undefined));
  await settle(page, () => false);
  assert.ok(!layer(page));
  page.unmount();
});

test('the aircraft row reads on by default, posts the switch, and says so on an own picture', async () => {
  const page = await settings(setupWith());
  const row = () => card(page).querySelector<HTMLButtonElement>('button[aria-label="Show my aircraft on the wallpaper"]')!;
  assert.equal(row().getAttribute('aria-checked'), 'true');
  page.click(row());
  await tick();
  assert.deepEqual(page.setupPosts, [['wallpaper', { showAircraft: false }]]);
  page.unmount();
  const mine = await settings(setupWith({ picture: OWN, own: [OWN] }));
  assert.match(card(mine).textContent!, /Your own pictures never carry an aircraft/);
  mine.unmount();
});

test('the panels slider is 70 to 100 in steps of 5, and Show tips and Reduce movement post their switch', async () => {
  const page = await settings(setupWith({ panelOpacity: 85 }));
  const panels = page.find<HTMLInputElement>('input[data-panel-opacity]');
  assert.deepEqual([panels.min, panels.max, panels.step, panels.value], ['70', '100', '5', '85']);
  const row = [...card(page).querySelectorAll('.wp-list-row')].find((r) => r.querySelector('.wp-list-row__title')?.textContent === 'Show tips');
  assert.ok(row);
  page.click(row.querySelector('button')!);
  await tick();
  assert.deepEqual(page.setupPosts.map((p) => Object.keys(p[1] as object)[0]), ['showTips']);
  page.unmount();
});

const panelsInput = (page: Page) => page.find<HTMLInputElement>('input[data-panel-opacity]');
const dragPanels = (page: Page, value: number) => {
  const set = Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!;
  act(() => {
    set.call(panelsInput(page), String(value));
    panelsInput(page).dispatchEvent(new window.Event('input', { bubbles: true }));
  });
};
const releasePanels = (page: Page) => act(async () => { panelsInput(page).dispatchEvent(new window.Event('pointerup', { bubbles: true })); });
const rootPanels = () => window.document.documentElement.style.getPropertyValue('--panel-opacity');

test('the panels slider previews while dragging, posts once on release, and a refusal snaps back', async () => {
  const { waiting, postSetup } = held();
  const page = await settings(setupWith({ panelOpacity: 100 }), { postSetup });
  dragPanels(page, 90);
  dragPanels(page, 80);
  assert.equal(rootPanels(), '80%');
  assert.equal(page.find('.wp-panel-preview').getAttribute('style')?.includes('80%'), true);
  assert.equal(page.setupPosts.length, 0);
  await releasePanels(page);
  assert.deepEqual(page.setupPosts, [['wallpaper', { panelOpacity: 80 }]]);
  await waiting[0].refuse(new CoreError('No.', 400, 'bad-panel'));
  assert.equal(panelsInput(page).value, '100');
  assert.equal(rootPanels(), '100%');
  page.unmount();
});

test('Reduce movement puts data-motion on the page root', async () => {
  const view = setupWith({ reduceMotion: false });
  const page = await settings(view, { postSetup: async () => setupWith({ reduceMotion: true }, 'next') });
  const row = [...card(page).querySelectorAll('.wp-list-row')].find((r) => r.querySelector('.wp-list-row__title')?.textContent === 'Reduce movement')!;
  page.click(row.querySelector('button')!);
  await tick();
  assert.deepEqual(page.setupPosts, [['wallpaper', { reduceMotion: true }]]);
  page.update({ ...withWall(load('start-empty')), look: { panelOpacity: 100, showTips: true, reduceMotion: true } } as Snapshot);
  assert.equal(window.document.documentElement.getAttribute('data-motion'), 'reduced');
  page.unmount();
});
