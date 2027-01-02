import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import postcss from 'postcss';
import { createElement as h, draw, part, window } from '../../testing/ui.ts';
import { stepRows } from './bands.ts';

const AppShell = await part('shell/AppShell');
const line = (file: string) => readFileSync(new URL(`../../../../../design-system/line/${file}`, import.meta.url), 'utf8');
const css = line('components/app-shell.css'), tokens = line('tokens.css');
const frame = { place: 'pc', nav: h('nav', null, 'nav'), header: h('header', null, 'header') };
/** The styles of a part for every window; `at` for those of one width. */
const styles = (part: string, at = '') => {
  const out: Record<string, string> = {};
  postcss.parse(css).walkRules((rule) => {
    const media = (rule.parent as any).name === 'media' ? (rule.parent as any).params : '';
    if (media === at && rule.selector === `.wl-app-shell${part}`) rule.walkDecls((d) => { out[d.prop] = d.value; });
  });
  return out;
};

test('the values are seen first and the sentence is read first; the form, the frequency and the line follow', () => {
  const { find } = draw(h(AppShell, { ...frame, stage: { values: 'values ', sentence: 'sentence ', boxes: 'boxes ', set: 'set ', atc: 'atc ', next: 'next ', actions: 'actions ', line: 'line ', between: 'between ', foot: 'foot' } }));
  assert.equal(find('main').textContent, 'sentence values boxes set atc next actions line between foot');
  assert.equal(styles('__values').order, '-1');
  assert.ok(find('.wl-app-shell__side').classList.contains('wl-app-shell__side--atc'));
  // No other part changes its place in the order.
  assert.equal(css.match(/[ {]order:/g)!.length, 1);
});

test('a question with three buttons or more has them under its words in a narrow window, and beside presses the words keep room', () => {
  const buttons = (n: number, kind?: string) => Array.from({ length: n }, (_, i) => h('button', { kind, key: `${kind}${i}` } as object, 'x')), ask = (key: string, presses: unknown[]) => ({ key, name: key, sentence: 'words', presses });
  const { place } = draw(h(AppShell, { ...frame, stage: { line: 'line', asks: [ask('three', buttons(3)), ask('two', [...buttons(2), ...buttons(1, 'link')]), ask('none', [])] } }));
  assert.deepEqual([...place.querySelectorAll<HTMLElement>('.wl-app-shell__ask')].map((e) => e.dataset.many), ['true', undefined, undefined]);
  assert.equal(styles('__ask[data-many="true"]', '(max-width: 1160px)')['grid-template-columns'], 'minmax(0, 1fr)');
  assert.match(styles('__ask')['grid-template-columns'], /^minmax\(calc\(var\(--wl-size-hit\) \* 7\), 1fr\) auto$/);
});

test('the press of a row stands right after its words, and under them in a narrow window', () => {
  const { place } = draw(h(AppShell, { ...frame, stage: { line: 'line', asks: [{ key: 'counts', name: 'counts', sentence: 'words', presses: [h('button', { key: 'x' }, 'x')] }, { key: 'none', name: 'none', sentence: 'words', presses: [] }] } }));
  assert.deepEqual([...place.querySelectorAll('.wl-app-shell__ask')].map((e) => e.querySelectorAll('.wl-app-shell__presses button').length), [1, 0]);
  assert.equal(styles('__ask[data-one="true"]', 'not (max-width: 900px)')['grid-template-columns'], 'auto minmax(min-content, 1fr)');
  // The first row stands where a page with one sentence has it.
  assert.equal(styles('__ask:first-child')['padding-top'], '0');
  assert.deepEqual([...place.querySelectorAll<HTMLElement>('.wl-app-shell__ask')].map((e) => e.dataset.one), ['true', undefined]);
  assert.equal(styles('__ask', '(max-width: 900px)')['grid-template-columns'], 'minmax(0, 1fr)');
});

test('on a phone a Stop that comes stands beside words that have its height, and a countdown beside a question under the presses', () => {
  assert.match(styles('__ask[data-steady][data-one="true"]', '(max-width: 700px)')['grid-template-columns'], /^minmax\(0, 1fr\) auto$/);
  const row = (key: string, late: boolean) => ({ key, name: key, sentence: `${key} `, late, steady: true }), stage = { line: 'line', asks: [row('asks', false), row('counts', true)], actions: 'press ' }, { matchMedia } = window;
  for (const phone of [false, true]) {
    window.matchMedia = ((media: string) => ({ matches: phone, media, addEventListener() {}, removeEventListener() {} })) as never;
    assert.match(draw(h(AppShell, { ...frame, stage })).find('main').textContent!, phone ? /asks press counts/ : /asks counts press/);
  }
  window.matchMedia = matchMedia;
});

test('a part without content leaves no empty band, and a page without a stage is one page', () => {
  const { place, find, again } = draw(h(AppShell, { ...frame, stage: { line: 'line' } }));
  assert.equal(place.querySelector('.wl-app-shell__said, .wl-app-shell__values, .wl-app-shell__form, .wl-app-shell__side, .wl-app-shell__pictures, .wl-app-shell__between, .wl-app-shell__foot'), null);
  assert.equal(find('main').dataset.foot, 'none', 'and the line gets the room of the foot');
  assert.equal(place.querySelector('h1'), null);
  again(h(AppShell, { ...frame, title: 'Cruise', stage: { line: 'line', foot: 'weather' } }));
  assert.deepEqual([find('main').dataset.foot, find('.wl-app-shell__airports').textContent, find('main h1.wl-said').textContent], [undefined, 'weather', 'Cruise']);
  assert.equal(find('main').dataset.before, undefined);
  again(h(AppShell, { ...frame, place: 'device', banner: 'banner' }, 'page'));
  assert.equal(find('main').className, 'wl-app-shell__page');
  assert.equal(find('.wl-app-shell').dataset.place, 'device');
  assert.equal(find('.wl-app-shell__head').textContent, 'bannerheader');
});

test('one ground lies behind everything: the sky, or the flat tone', () => {
  const { find, place, again } = draw(h(AppShell, frame, 'page'));
  assert.equal(find('.wl-app-shell').firstElementChild, find('.wl-sky-ground[data-sky="none"][aria-hidden="true"]'));
  again(h(AppShell, { ...frame, sky: h('i', { className: 'sky' }) }, 'page'));
  assert.equal(find('.wl-app-shell').firstElementChild, find('.sky'));
  assert.equal(place.querySelector('.wl-sky-ground'), null);
  assert.doesNotMatch(css, /background|border|outline|box-shadow/);
});

test('a sheet, a dialog or a toast of the page lies over the rail and the bottom bar: no band makes a layer of its own', () => {
  const layered: string[] = [];
  postcss.parse(css).walkRules((rule) => rule.walkDecls(/^(z-index|isolation|opacity|filter|will-change|contain)$/, () => { layered.push(rule.selector); }));
  assert.deepEqual(layered, ['.wl-app-shell__nav']);
  // The distance alone is moved by transform; nothing opens in it.
  const moved: string[] = [];
  postcss.parse(css).walkDecls('transform', (d) => { if (d.value !== 'none') moved.push((d.parent as any).selector); });
  assert.deepEqual(moved, ['.wl-app-shell__between']);
  assert.equal(styles('__nav')['z-index'], 'var(--wl-layer-sticky)');
  const layer = (name: string) => Number(new RegExp(`--wl-layer-${name}: (\\d+)`).exec(tokens)![1]);
  for (const name of ['popover', 'sheet', 'dialog', 'toast']) assert.ok(layer(name) > layer('sticky'), name);
});

test('the distance keeps its room to the weather in a narrow window, and the next frequency stands beside the call', () => {
  assert.equal(styles('__between', '(max-width: 900px)')['margin-bottom'], 'var(--wl-space-6)');
  assert.equal(styles('__call', '(max-width: 1160px)')['grid-auto-flow'], 'column');
});

test('risk 4: the shell is as high as the window and cuts, and the page inside it scrolls', () => {
  assert.equal(styles('').height, 'var(--wl-size-view)');
  assert.equal(styles('').overflow, 'hidden');
  for (const part of ['__page', '__stage']) {
    assert.equal(styles(part)['overflow-y'], 'auto', part);
    assert.equal(styles(part)['min-height'], '0', part);
  }
  // Cut off at the scene's own sizes: the scene AppShell, view box, in a browser.
  assert.match(readFileSync(new URL('../gallery/scenes/AppShell.tsx', import.meta.url), 'utf8'), /the page inside does not scroll/);
});

test('before the flight the line has its own height under the form and the foot takes the rest; in flight the line takes it', () => {
  assert.equal(styles('__stage[data-before="true"]')['grid-template-rows'], 'min-content var(--wl-size-stops) minmax(min-content, 1fr)');
  assert.equal(styles('__stage')['grid-template'], 'min-content minmax(min-content, 1fr) minmax(min-content, var(--wl-size-foot)) / minmax(0, 1fr)');
  // The foot has its height where there is room, and is as high as its words in a full window.
  assert.equal(styles('__foot')['min-height'], undefined);
  // At least as high as an empty foot, and as the small steps under it need.
  assert.equal(styles('__line')['min-height'], 'var(--wl-size-foot)');
  assert.equal(draw(h(AppShell, { ...frame, stage: { line: 'line', before: true } })).find('main').dataset.before, 'true');
});

test('the axis of an airport and the bands have a token for each kind of window, and the drawings go on behind the rail', () => {
  const [wide, narrow, , phone] = [tokens.slice(0, tokens.indexOf('@media')), ...tokens.split('@media').slice(1)];
  assert.match(wide, /--wl-size-axis: 199px/);
  assert.match(narrow, /--wl-size-axis: 187px/);
  for (const size of ['top', 'stops']) for (const at of [wide, phone]) assert.match(at, new RegExp(`--wl-size-${size}: \\d+px`));
  assert.equal(styles('__pictures').left, 'calc(var(--wl-size-rail) * -1)');
  assert.equal(styles('__pictures', '(max-width: 700px)').left, '0');
  const { find } = draw(h(AppShell, { ...frame, stage: { line: 'line', pictures: 'cities' } }));
  assert.equal(find('.wl-app-shell__pictures').getAttribute('aria-hidden'), 'true');
});

test('in flight every stage has the room of the fullest, but not with small steps on a phone, nor in a window without the height for it', () => {
  const was = window.matchMedia, on = (stage: object) => { const { find } = draw(h(AppShell, { ...frame, stage: { line: 'line', values: 'values', atc: 'atc', flying: true, ...stage } })); return ['now', 'side', 'call'].filter((part) => find('main').querySelector(`.wl-app-shell__${part}`)).map((part) => find(`.wl-app-shell__${part}`).classList.contains(`wl-app-shell__${part}--fly`)); };
  assert.deepEqual([on({}), on({ tight: true }), on({ flying: false })], [[true, true, true], [true, true, true], [false, false, false]]);
  const fits = (width: number, height: number) => { window.matchMedia = ((media: string) => ({ matches: media.split(', ').some((one) => [...one.matchAll(/(min|max)-(width|height): (\d+)/g)].every(([, end, side, px]) => (end === 'min' ? 1 : -1) * ((side === 'width' ? width : height) - Number(px)) >= 0)), addEventListener() {}, removeEventListener() {} })) as never; };
  fits(375, 812);
  assert.deepEqual([on({}), on({ tight: true }), on({ atc: undefined, next: 'next', actions: 'back' })[0]], [[true, true, true], [false, false, false], false]);
  // Without a connection the place of the call stays for its press; a flight without a network has none.
  assert.deepEqual([on({ atc: undefined, network: true, actions: 'away' }), on({ atc: undefined, network: true, actions: ['one', 'two'] })[0], on({ atc: undefined })], [[true, true, true], false, [true]]);
  for (const [width, height, room] of [[375, 740, false], [390, 797, true], [800, 1280, true], [900, 650, false], [1024, 768, true], [1024, 650, false], [1280, 650, true]] as const) { fits(width, height); assert.equal(on({})[0], room, `${width} x ${height}`); }
  window.matchMedia = was;
});

test('only a stage with small steps or several questions leaves the drawn weather out in a low window', () => {
  const low: string[] = [];
  postcss.parse(css).walkDecls('display', (d) => { const rule = d.parent as any; if (d.value === 'none') low.push(`${rule.parent.params} ${rule.selector}`); });
  assert.deepEqual(low, ['(max-height: 700px) .wl-app-shell__stage[data-tight="true"] .wl-app-shell__pictures']);
  const { find, again } = draw(h(AppShell, { ...frame, stage: { line: 'line', pictures: 'cities' } }));
  assert.equal(find('main').dataset.tight, undefined);
  again(h(AppShell, { ...frame, stage: { line: 'line', pictures: 'cities', tight: true } }));
  assert.equal(find('main').dataset.tight, 'true');
  assert.doesNotMatch(line('components/conditions.css'), /max-height|display: none/, 'the drawing itself knows nothing of the window');
});

test('the rows of steps: a number for each check size, fewer in a lower window, never none', () => {
  assert.deepEqual([[1280, 800], [1392, 814], [1024, 768], [800, 1280], [390, 844]].map(([w, high]) => stepRows(w, high)), [6, 6, 5, 16, 6]);
  assert.equal(stepRows(1280, 799), 5);
  assert.equal(stepRows(1280, 744), 4);
  assert.equal(stepRows(1024, 300), 1);
  assert.equal(stepRows(1920, 1080), 6);
  // The widths are those of the styles.
  for (const width of [700, 900, 1160]) assert.ok(css.includes(`max-width: ${width}px`), String(width));
});
