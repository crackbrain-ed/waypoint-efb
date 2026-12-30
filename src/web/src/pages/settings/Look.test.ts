// Settings, Look: every setting of today's wallpaper card has its row, its press and today's route; and what the page draws behind itself.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import type { PluginCatalogue, SetupView } from '../../state.ts';
import { act, close, document, source, window } from '../../testing/dom.ts';
import { lit, measured, openLook, own, sceneMade, slide, slow, told, uuid, wait, type LookOptions } from '../../testing/look.ts';
import { openLine, until } from '../../testing/line.ts';
import { core, tick } from '../../testing/settings.ts';
import { load } from '../../testing/snapshots.ts';

const { write } = await source('/src/wire/keep.ts') as typeof import('../../wire/keep.ts');
const { followTheme } = await source('/src/ui/base/theme.ts') as typeof import('../../ui/base/theme.ts');
const { read, subscribe } = await source('/src/wire/keep.ts') as typeof import('../../wire/keep.ts');
after(() => { window.close(); return close(); });
const root = document.documentElement, theme = (to: 'dark' | 'light') => act(async () => { root.setAttribute('data-wl-theme', to); });
const WHITE = [[250, 250, 250]] as const, BLACK = [[4, 4, 4]] as const;
/** A picture is measured once for as long as the page is open, so each has one light in this file; any other is grey. */
lit({ 'night-approach': BLACK, 'spring-hills': WHITE, 'golden-coast': 'refused' });
afterEach(() => { write('theme', null); root.removeAttribute('data-wl-theme'); });
type Open = Awaited<ReturnType<typeof openLook>>;
/** What went out last: the end of its route, and its fields. */
const last = ({ sent }: Open) => [sent.at(-1)!.url.replace('/api/setup/', ''), Object.fromEntries(Object.entries(sent.at(-1)!.body ?? {}).filter(([key]) => key !== 'version'))];
const on = (o: Open, key: string) => o.row(key).querySelector('[role="switch"]')!.getAttribute('aria-checked');
const rows = ({ page }: Open) => page.all('.wl-sections__one:first-of-type .wl-sections__inner .wl-row__name').map((n) => n.textContent);
const NAMES = ['Sky, by time of day', 'Dusk over the city', 'Above the clouds', 'Night approach', 'Stars at cruise', 'Golden coast', 'Chart lines', 'Winter dawn', 'Spring hills', 'Summer coast', 'Autumn hills'];

test('with the sky the rows of a picture are away and the others stay, in their order', async () => {
  const o = await openLook();
  assert.deepEqual(rows(o), ['What wayPoint calls you', 'Theme', 'Behind the page', 'Movement', 'Show tips', 'Show the Charts button']);
  assert.deepEqual(o.tiles(), NAMES);
  assert.equal(o.share(), null);
  assert.equal(o.page.find('#look-pictures [aria-checked="true"]').textContent, NAMES[0]);
  o.end();
});

test('risk 3: every setting of today has its row, and one press of it sends its one field through the route of today', async () => {
  const o = await openLook({ look: { picture: 'chart-lines', own: [own(1)] } });
  assert.deepEqual(rows(o), ['What wayPoint calls you', 'Theme', 'Behind the page', 'Picture shows through', 'Accent over the picture', 'Boxes and lists, solid', 'My aircraft on the picture', 'Only the sky in flight', 'Movement', 'Show tips', 'Show the Charts button']);
  const tile = (name: string) => o.page.all('#look-pictures [role="radio"]').find((t) => t.textContent === name)!;
  for (const [name, picture] of [['Winter dawn', 'winter-dawn'], ['Your picture 1', own(1)], ['Sky, by time of day', 'none']] as const) {
    o.page.click(tile(name));
    await tick();
    assert.deepEqual(last(o), ['wallpaper', { picture }]);
    await o.take({ picture: picture === 'none' ? null : picture });
  }
  o.page.click(tile('Chart lines'));
  await tick();
  await o.take({ picture: 'chart-lines' });
  for (const [key, press, field, to] of [['look-aircraft', 'set.bg.aircraft', 'showAircraft', false], ['look-skyonly', 'set.bg.skyonly', 'plainInFlight', true], ['look-tips', 'set.look.tips', 'showTips', false]] as const) {
    await o.press(key, press);
    assert.deepEqual(last(o), ['wallpaper', { [field]: to }]);
    await o.take({ [field]: to });
    assert.equal(on(o, key), String(to));
  }
  await o.press('look-motion', 'set.look.motion', 'Less');
  assert.deepEqual(last(o), ['wallpaper', { reduceMotion: true }]);
  await o.take({ reduceMotion: true });
  await o.press('look-tint', 'set.bg.tint');
  const options = [...document.querySelectorAll<HTMLElement>('[role="option"]')];
  assert.deepEqual(options.map((e) => [e.querySelector('.wl-select-box__text')!.textContent, !!e.querySelector('.wl-select-box__swatch')]), [["The theme's", true], ['Blue', true], ['Green', true], ['Amber', true], ['Violet', true]]);
  o.page.click(options[2]);
  await tick();
  assert.deepEqual(last(o), ['wallpaper', { tint: 'green' }]);
  await o.take({ tint: 'green' });
  await o.press('look-charts', 'set.chartsButton');
  assert.deepEqual(last(o), ['charts', { on: false }]);
  await o.take({}, { chartsButton: false });
  assert.equal(on(o, 'look-charts'), 'false');
  o.page.click(o.page.button('Remove Your picture 1'));
  await tick();
  assert.deepEqual(last(o), ['wallpapers/remove', { id: own(1) }]);
  o.end();
});

test('the name is typed and saved, the core says why it was refused, and only the program\'s own window has the row', async () => {
  const o = await openLook();
  const field = o.row('look-name').querySelector('input')!;
  assert.deepEqual([field.placeholder, field.maxLength, field.value], ['nothing', 20, '']);
  o.type('look-name', 'Example');
  await o.press('look-name', 'set.name', 'SaveSave: What wayPoint calls you');
  assert.deepEqual(last(o), ['name', { name: 'Example' }]);
  await o.refuse('A name has at most 20 letters.');
  assert.match(o.text('look-name'), /A name has at most 20 letters\./);
  assert.equal(field.value, 'Example', 'what was typed stays');
  await o.press('look-name', 'set.name', 'SaveSave: What wayPoint calls you');
  await o.take({}, { callMe: 'Example' });
  assert.match(o.text('look-name'), /Saved/);
  o.end();
  const phone = await openLook({ device: true });
  assert.equal(rows(phone)[0], 'Theme');
  phone.end();
});

test('the theme is on at once, is kept in this browser and never sent', async () => {
  const stop = followTheme(root, () => read('theme'), subscribe), o = await openLook();
  assert.equal(o.page.find('#look-theme').closest('.wl-row')!.querySelector('[aria-checked="true"]')!.textContent, 'As Windows');
  for (const [text, value] of [['Light', 'light'], ['Dark', 'dark']] as const) {
    await o.press('look-theme', 'set.theme', text);
    assert.deepEqual([root.getAttribute('data-wl-theme'), window.localStorage.getItem('wl-theme') ?? read('theme')], [value, value]);
    assert.equal(o.row('look-theme').querySelector('[aria-checked="true"]')!.textContent, text);
  }
  assert.equal(o.sent.length, 0);
  o.end();
  stop();
});

test('risk 2: strengths 45, 60 and 90 are drawn as today; one under 40 is drawn at the limit, and stays as it is saved until the slider moves', async () => {
  for (const [strength, share] of [[45, 55], [60, 40], [90, 10], [40, 60], [20, 60], [0, 60]]) {
    const o = await openLook({ look: { picture: 'night-approach', strength } });
    assert.equal(o.share(), share, `${strength}`);
    assert.deepEqual([o.range('look-show').value, o.range('look-show').min, o.range('look-show').max], [String(share), '10', '60']);
    assert.equal(o.sent.length, 0);
    if (strength === 20) {
      slide(o.range('look-show'), [59]);
      await tick();
      assert.deepEqual(last(o), ['wallpaper', { strength: 41 }]);
    }
    o.end();
  }
});

test('risk 1: the slider ends at the limit of the picture, in each theme, and says where it shows more', async () => {
  const o = await openLook({ look: { picture: 'spring-hills', strength: 45 } });
  assert.deepEqual([o.share(), o.range('look-show').max, o.range('look-show').disabled], [5, '5', true]);
  assert.match(o.text('look-show'), /With more of it the words would be hard to read\. This picture shows more in the Light theme\./, 'closed, it says why');
  await theme('light');
  assert.deepEqual([o.share(), o.range('look-show').max, o.range('look-show').disabled], [55, '60', false]);
  assert.doesNotMatch(o.text('look-show'), /shows more|hard to read/);
  o.end();
  const dark = await openLook({ look: { picture: 'night-approach' } });
  assert.deepEqual([dark.share(), dark.range('look-show').max], [6, '6']);
  assert.match(dark.text('look-show'), /This picture shows more in the Dark theme\./);
  dark.end();
});

test('a picture that is not measured, or that the canvas may not read, has the lowest limit', async () => {
  const o = await openLook({ look: { picture: 'golden-coast' } });
  assert.deepEqual([o.share(), o.range('look-show').max], [5, '5']);
  assert.match(o.text('look-show'), /With more of it the words would be hard to read\./, 'nobody knows whether the other theme shows more');
  o.end();
});

test('risk 6: a drag of 50 steps sends nothing on its way, and one value when it is let go; the page behind follows each step', async () => {
  const o = await openLook({ look: { picture: 'night-approach', strength: 90 } });
  slide(o.range('look-show'), Array.from({ length: 50 }, (_, i) => 11 + i), false);
  assert.deepEqual([o.sent.length, o.share(), o.range('look-show').value], [0, 60, '60']);
  slide(o.range('look-show'), [33]);
  await tick();
  assert.equal(o.sent.length, 1);
  assert.deepEqual(last(o), ['wallpaper', { strength: 67 }]);
  await o.take({ strength: 67 });
  assert.deepEqual([o.sent.length, o.share(), o.range('look-show').value], [1, 33, '33']);
  await wait(350);
  assert.equal(o.sent.length, 1, 'the rest after it sends nothing more');
  o.end();
});

test('risk 6: held still for 300 ms it is saved; while that is on its way only the newest of what comes goes out', async () => {
  const o = await openLook({ look: { picture: 'night-approach', strength: 90 } });
  slide(o.range('look-show'), [20], false);
  await wait(200);
  assert.equal(o.sent.length, 0);
  await wait(150);
  assert.deepEqual([o.sent.length, last(o)], [1, ['wallpaper', { strength: 80 }]]);
  for (const value of [25, 30, 35]) slide(o.range('look-show'), [value]);
  await tick();
  assert.equal(o.sent.length, 1);
  await o.take({ strength: 80 });
  assert.equal(o.share(), 35, 'the page keeps what the finger chose');
  assert.deepEqual([o.sent.length, last(o)], [2, ['wallpaper', { strength: 65 }]]);
  await o.take({ strength: 65 });
  assert.deepEqual([o.sent.length, o.share()], [2, 35]);
  o.end();
});

test('a refused save puts the slider and the page back, and says why at the row', async () => {
  const o = await openLook({ look: { picture: 'night-approach', strength: 60, panelOpacity: 85 } });
  slide(o.range('look-show'), [20]);
  await tick();
  assert.equal(o.share(), 20);
  await o.refuse('The settings file is locked.');
  assert.deepEqual([o.share(), o.range('look-show').value], [40, '40']);
  assert.match(o.text('look-show'), /The settings file is locked\./);
  slide(o.range('look-solid'), [70]);
  await tick();
  assert.deepEqual([last(o), root.style.getPropertyValue('--wl-color-box')], [['wallpaper', { panelOpacity: 70 }], 'rgba(23, 27, 33, 0.7)']);
  await o.refuse('The settings file is locked.');
  assert.deepEqual([root.style.getPropertyValue('--wl-color-box'), o.range('look-solid').value], ['rgba(23, 27, 33, 0.85)', '85']);
  assert.match(o.text('look-solid'), /The settings file is locked\./);
  assert.doesNotMatch(o.text('look-show'), /locked/);
  o.end();
  assert.equal(root.style.getPropertyValue('--wl-color-box'), '', 'the boxes are solid again when the page is gone');
});

test('a lost core: nothing is sent, the row says so and everything stays as it was', async () => {
  const o = await openLook({ look: { picture: 'night-approach', strength: 60 } }), { session, page } = o;
  act(() => { page.update(told(load('start-empty'), { picture: 'night-approach', strength: 60 }), true); });
  const state = session.getState();
  session.getState = () => ({ ...state, lost: true });
  slide(o.range('look-show'), [20]);
  await tick();
  assert.deepEqual([o.sent.length, o.share(), o.range('look-show').value], [0, 40, '40']);
  assert.match(o.text('look-show'), /wayPoint isn't answering\. Nothing was changed\./);
  page.click(page.all('#look-pictures [role="radio"]')[4]);
  await tick();
  assert.equal(o.sent.length, 0);
  assert.match(page.find('#look-pictures').textContent!, /wayPoint isn't answering\. Nothing was changed\./);
  assert.equal(page.find('#look-pictures [aria-checked="true"]').textContent, 'Night approach');
  o.end();
});

/** A canvas that writes, and a decoder that knows only some files. */
async function files(run: () => Promise<void>, decoded: () => Promise<unknown> = async () => ({ width: 4000, height: 3000, close: () => {} })) {
  const canvas = window.HTMLCanvasElement.prototype, before = canvas.toBlob;
  canvas.toBlob = (done: BlobCallback, type?: string) => done(new Blob(['written'], { type }));
  Object.assign(globalThis, { createImageBitmap: (file: File) => (file.name.startsWith('broken') ? Promise.reject(new Error('no')) : decoded()) });
  try { await run(); } finally {
    canvas.toBlob = before;
    delete (globalThis as Record<string, unknown>).createImageBitmap;
  }
}
async function pick({ page }: Open, name: string, type: string, size = 10) {
  const input = page.find<HTMLInputElement>('input[type="file"]'), file = new window.File(['x'], name, { type });
  Object.defineProperty(file, 'size', { value: size });
  Object.defineProperty(input, 'files', { value: [file], configurable: true });
  await act(async () => { input.dispatchEvent(new window.Event('change', { bubbles: true })); });
  await tick();
}
const TAG = '<img src=x onerror=alert(1)>.jpg';

test('risk 5: a file that will not do is refused with its words, nothing is sent, and its name is nowhere', () => files(async () => {
  const o = await openLook();
  assert.equal(o.page.find<HTMLInputElement>('input[type="file"]').accept, 'image/jpeg,image/png,image/webp');
  for (const [name, type, size, words] of [
    ['a.gif', 'image/gif', 10, 'Choose a JPG, PNG or WebP picture.'], ['a.svg', 'image/svg+xml', 10, 'Choose a JPG, PNG or WebP picture.'], ['private-name.jpg', 'image/jpeg', 20 * 1024 * 1024 + 1, 'The picture is too large: 20 MB at most.'],
    [`broken${TAG}`, 'image/jpeg', 10, 'That file is not a picture wayPoint can use.'],
  ] as const) {
    await pick(o, name, type, size);
    const at = o.page.find('#look-pictures');
    assert.ok(at.textContent!.includes(words), words);
    assert.ok(!at.innerHTML.includes(name) && !o.page.text().includes('private-name'));
    assert.ok(o.page.button('Add your own'), 'another can be picked at once');
  }
  assert.equal(o.sent.length, 0);
  o.end();
}));

test('a good file: "Reading the picture." with the ring while it is read and sent, then it stands with the others', () => {
  let ready = () => {};
  return files(async () => {
    const o = await openLook();
    await pick(o, TAG, 'image/jpeg');
    const tile = () => o.page.find('[data-press="set.wallpaper.add"]');
    assert.deepEqual([tile().textContent, tile().getAttribute('aria-busy'), !!tile().querySelector('.wl-working-ring'), o.sent.length], ['Reading the picture.', 'true', true, 0]);
    ready();
    await tick();
    assert.deepEqual(o.sent.map((s) => s.url), ['/api/setup/wallpapers/add']);
    assert.equal(tile().textContent, 'Reading the picture.');
    await o.take({ own: [own(1)] });
    assert.deepEqual([tile().textContent, o.tiles().at(-1)], ['Add your own', 'Your picture 1']);
    assert.ok(!document.body.innerHTML.includes('onerror'));
    o.end();
  }, () => new Promise((ok) => { ready = () => ok({ width: 4000, height: 3000, close: () => {} }); }));
});

test('an add the core refuses says why, and the place is free again', () => files(async () => {
  const o = await openLook();
  await pick(o, 'a.jpg', 'image/jpeg');
  await o.refuse('You have six pictures.');
  assert.match(o.page.find('#look-pictures').textContent!, /Add your own.*You have six pictures\./);
  o.end();
}));

test('six own pictures: no place for another, each can be removed, and none is asked for twice', async () => {
  const six = [1, 2, 3, 4, 5, 6].map(own), o = await openLook({ look: { own: six, picture: own(6) } }), at = o.page.find('#look-pictures');
  assert.deepEqual(o.tiles().slice(11), [1, 2, 3, 4, 5, 6].map((n) => `Your picture ${n}`));
  assert.match(at.textContent!, /Six of six.*You have six pictures\. Remove one to add another\./);
  assert.equal(o.page.all('[data-press="set.wallpaper.add"]').length, 0);
  assert.equal(o.page.all('[data-press="set.wallpaper.remove"]').length, 6);
  assert.deepEqual([...o.page.thumbsAsked].sort(), six);
  o.page.click(o.page.button('Remove Your picture 6'));
  await tick();
  assert.equal(o.page.find('#look-pictures [value="own-6"]').getAttribute('aria-busy'), 'true');
  await o.take({ own: six.slice(0, 5), picture: null });
  assert.deepEqual([o.page.all('[data-press="set.wallpaper.add"]').length, o.page.find('#look-pictures [aria-checked="true"]').textContent, o.share()], [1, NAMES[0], null]);
  o.end();
});

test('risk 4: only pictures of this PC are drawn: those that ship, and those the page has read with its token', async () => {
  const o = await openLook({ look: { own: [own(1), own(2), own(3), '../../secret', 'https://example.test/x.png'], picture: own(1) }, waits: [own(2)], broken: [own(3), '../../secret', 'https://example.test/x.png'] });
  const all = [...document.querySelectorAll('img')].map((i) => i.getAttribute('src')!);
  assert.ok(all.length > 10);
  for (const src of all) assert.ok(/^\/(?!\/)/.test(src) || src === `blob:http://127.0.0.1/${uuid(1)}`, src);
  assert.equal(o.sky().querySelector('img')!.getAttribute('src'), `blob:http://127.0.0.1/${uuid(1)}`);
  assert.ok(!document.body.innerHTML.includes('src="https:') && !document.body.innerHTML.includes('src="../'));
  const of = (id: string) => o.page.all<HTMLButtonElement>('#look-pictures [role="radio"]').find((t) => t.value === id)!;
  assert.deepEqual([of(own(2)).disabled, !!of(own(2)).querySelector('.wl-working-ring')], [true, true], 'one that is still being read has the ring');
  assert.deepEqual([of(own(3)).disabled, of(own(3)).querySelectorAll('img').length, of(own(3)).textContent], [false, 0, 'Your picture 3'], 'one that can\'t be read has its name, and can be chosen or removed');
  o.end();
});

test('risk 7: each picture is measured once, as wide as a screen', async () => {
  const o = await openLook({ look: { own: [own(7)], picture: own(7) } });
  slide(o.range('look-show'), [12, 13]);
  await tick();
  await theme('light');
  assert.equal(measured.filter((m) => m.src.includes(uuid(7))).length, 1);
  assert.ok(measured.every(({ width }) => width === 2560));
  o.end();
});

test('a phone changes what it changes today, and adds and names nothing', async () => {
  const o = await openLook({ device: true, look: { picture: 'chart-lines', own: [own(1)] } });
  assert.equal(o.page.all('[data-press="set.wallpaper.add"], [data-press="set.name"], input[type="file"]').length, 0);
  assert.match(o.page.find('#look-pictures').textContent!, /Add your own pictures on the PC\.$/);
  for (const press of ['set.bg.pick', 'set.wallpaper.remove', 'set.bg.show', 'set.bg.tint', 'set.bg.boxes', 'set.bg.aircraft', 'set.bg.skyonly', 'set.look.tips', 'set.look.motion', 'set.chartsButton', 'set.theme']) assert.ok(o.page.all(`[data-press="${press}"]`).length > 0, press);
  o.end();
});

const without = (off: 'state' | 'isOff') => (view: SetupView) => {
  const holds = core(view), charts = { id: 'charts', name: 'Example Charts', group: 'networks', icon: 'map', benefit: null, state: 'off', reason: null, ...(off === 'isOff' && { isOff: true }) };
  holds.catalogue = { ...holds.catalogue, plugins: [...holds.catalogue.plugins.filter((p) => p.id !== 'charts'), charts] } as PluginCatalogue;
  return holds;
};
test('risk 8: the Charts row has the name of the catalogue; with its plugin off it is off, says so and leads there', async () => {
  const { learn } = await source('/src/tools.ts') as typeof import('../../tools.ts'), holds = without('isOff');
  const o = await openLook({ holds: (view) => { const made = holds(view); learn(made.catalogue); return made; } });
  const row = o.row('look-charts');
  assert.match(row.textContent!, /Example Charts is off in Plugins\./);
  assert.doesNotMatch(row.textContent!, /Navigraph/);
  assert.deepEqual([on(o, 'look-charts'), row.querySelector<HTMLButtonElement>('[role="switch"]')!.disabled], ['false', true]);
  await o.press('look-charts', 'plg.toPlugins');
  assert.equal(document.activeElement!.id, 'plugin-charts');
  assert.equal(o.sent.length, 0);
  o.end();
  const { wholeCatalogue } = await import('../../testing/plugins.ts');
  learn(wholeCatalogue());
});

test('in flight with only the sky: no picture is drawn, the row says so, and the values are kept', async () => {
  const o = await openLook({ look: { picture: 'chart-lines', plainInFlight: true, strength: 60 }, flying: true });
  assert.equal(o.share(), null);
  assert.match(o.text('look-skyonly'), /Only the sky now: your flight is between off blocks and on blocks\./);
  assert.equal(o.page.find('#look-pictures [aria-checked="true"]').textContent, 'Chart lines');
  assert.ok(o.row('look-show'));
  o.end();
});

test('the accent is mixed into the sky over the picture, and into nothing without one', async () => {
  const middle = (o: Open) => o.sky().style.getPropertyValue('--wl-sky-ground-middle'), looks: LookOptions['look'][] = [{ picture: 'chart-lines', tint: 'theme' }, { picture: 'chart-lines', tint: 'amber' }, { picture: null, tint: 'amber' }], seen: string[] = [];
  for (const look of looks) {
    const o = await openLook({ look });
    seen.push(middle(o));
    o.end();
  }
  assert.equal(seen[0], seen[2]);
  assert.notEqual(seen[0], seen[1]);
});

test('while the settings\' file can\'t be read the rows say so and nothing can be pressed but the theme', async () => {
  const snapshot = load('start-empty');
  const plugins = snapshot.plugins?.map((p) => ({ ...p, reason: 'The settings file could not be read.' }));
  assert.ok(plugins?.length);
  const o = await openLook({ snapshot: { ...snapshot, plugins } });
  assert.deepEqual([...new Set(o.page.all('.wl-sections__one:first-of-type .wl-sections__inner [data-press]').map((e) => e.dataset.press))], ['set.theme']);
  assert.match(o.text('look-tips'), /Not read/);
  o.end();
});

test('the page of a flight: over a picture no city is drawn, the booked aircraft is in a picture that ships and never in an own one', async () => {
  const cruise = load('vatsim-cruise');
  const cities = async (look: Parameters<typeof told>[1]) => {
    const { page, end } = await openLine(told(cruise, look), { wallpaper: async () => new Blob(['x'], { type: 'image/jpeg' }) });
    await sceneMade('chart-lines', cruise);
    await tick();
    const seen = [page.all('.wl-city-backdrop').length > 0, page.all('.wl-sky-ground__picture').map((i) => i.getAttribute('src')!.slice(0, 18))] as const;
    end();
    return seen;
  };
  assert.deepEqual(await cities({}), [true, []]);
  const [city, [picture]] = await cities({ picture: 'chart-lines' });
  assert.deepEqual([city, picture], [false, 'data:image/svg+xml']);
  assert.match((await cities({ picture: 'chart-lines', showAircraft: false }))[1][0], /^\//);
  assert.match((await cities({ picture: own(1), own: [own(1)] }))[1][0], /^blob:/);
});

test('risk 1: another aircraft in the picture comes with its own light: how much shows never falls while it is measured', async () => {
  const flight = load('vatsim-cruise'), look = { picture: 'autumn-hills' }, { page, end } = await openLine(told(flight, look), {});
  const share = () => Math.round(100 * (1 - Number(page.find<HTMLElement>('.wl-sky-ground').style.getPropertyValue('--wl-sky-ground-veil')))), src = () => page.find('.wl-sky-ground__picture').getAttribute('src')!;
  await until(() => src().startsWith('data:'));
  const before = src(), steady = share(), seen: number[] = [];
  assert.ok(before.startsWith('data:') && steady > 6, `${steady} %`);
  Object.assign(slow, { of: 'data:', ms: 60 });
  const { plan, values } = flight.flight!, code = values?.aircraftType?.value ?? plan!.aircraftIcao, type = { source: 'pilot', value: code === 'A320' ? 'B738' : 'A320' };
  const other = { ...flight, flight: { ...flight.flight!, values: { ...values, aircraftType: { ...values?.aircraftType, ...type } } } } as typeof flight;
  act(() => page.update(told(other, look)));
  for (let i = 0; i < 40; i++) { await wait(10); seen.push(share()); }
  Object.assign(slow, { of: '', ms: 0 });
  assert.notEqual(src(), before, 'the other aircraft is there');
  assert.deepEqual([...new Set(seen)], [steady]);
  end();
});

test('the first choice is the sky itself, as it stands behind the page, and the flat ground where none is known', async () => {
  const o = await openLook(), tile = () => o.page.find<HTMLElement>('#look-pictures [role="radio"] .wl-sky-ground'), colours = (e: HTMLElement) => ['left', 'middle', 'right', 'tone'].map((part) => e.style.getPropertyValue(`--wl-sky-ground-${part}`));
  assert.ok(o.page.all('#look-pictures [role="radio"]')[0].contains(tile()));
  assert.equal(tile().querySelectorAll('img, svg').length, 0);
  assert.deepEqual([colours(tile()), tile().dataset.sky], [colours(o.sky()), o.sky().dataset.sky]);
  o.end();
});
