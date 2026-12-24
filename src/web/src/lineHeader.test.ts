// The header of Line on a phone 390 px wide: callsign, route, online state and clock stand in one line that never
// breaks, so a wide callsign pushes the clock to the right. Worked out from the styles and the font files themselves.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import postcss, { type AtRule } from 'postcss';
import { textWidth } from '../scripts/glyphs.mjs';
import { netShort, netWords } from './stage/net.ts';

const line = new URL('../../../design-system/line/', import.meta.url), read = (path: string) => readFileSync(new URL(path, line), 'utf8');
const fonts = { 400: readFileSync(new URL('fonts/B612-Regular.ttf', line)), 700: readFileSync(new URL('fonts/B612-Bold.ttf', line)) };

/** What a phone gets for each `selector property`: the rules without a condition, then those for a phone. */
function onPhone(css: string) {
  const out = new Map<string, string>();
  for (const phone of [false, true]) postcss.parse(css).walkDecls((d) => {
    let at = d.parent?.parent as AtRule | undefined, media = '';
    for (; at && at.type !== 'root' as string; at = at.parent as AtRule) if (at.name === 'media') media = at.params;
    if (phone ? media === '(max-width: 700px)' : !media) out.set(`${(d.parent as { selector?: string }).selector} ${d.prop}`, d.value);
  });
  return (key: string) => out.get(key) ?? assert.fail(`no ${key}`);
}

const token = onPhone(read('tokens.css')), net = onPhone(read('components/net-state.css'));
const value = (v: string) => { const name = /^var\((--[\w-]+)\)$/.exec(v)?.[1]; return name ? token(`:root ${name}`) : v; };
const px = (v: string) => { const n = /^([\d.]+)px$/.exec(value(v))?.[1]; assert.ok(n, `${v} is a size`); return +n; };
const wide = (text: string, font: string, bold = false) => { const [, weight, size] = /^(400|700) (\d+)px/.exec(value(font))!; return textWidth(fonts[bold ? 700 : +weight as 400 | 700], text) * +size; };

/** Where the clock ends when nothing is left between it and the online state, in px from the left edge. The callsign is whole. */
function clockEnds(callsign: string, words: string, header = read('components/header.css'), from = 'XEXA', to = 'XEXB') {
  const css = onPhone(header), font = css('.wl-header font'), gap = px(css('.wl-header gap'));
  const route = wide(from, font, true) + wide(' to ', font) + wide(to, font, true);
  const state = px(net('.wl-net-state__mark width')) + px(net('.wl-net-state gap')) + wide(words, font, words.endsWith(' lost'));
  return px('var(--wl-space-page)') + wide(callsign, css('.wl-header__id font')) + route + state + wide('09:50Z', font, true) + 3 * gap;
}

/** What each state says on a phone; the last one is the mock's. */
const WORDS = [...Object.entries(netWords).map(([state, w]) => (netShort[state as keyof typeof netShort] ?? w).replace('{network}', 'VATSIM')), 'Away, offline'];

/** The margin that is always left at the right. */
const right = px(onPhone(read('components/header.css'))('.wl-header padding-right'));

test('on a phone the clock stays on the screen beside a wide callsign of an airline or an aircraft', (t) => {
  // Three letters, two figures, two letters; and a registration. Between airports of invented and of the widest real codes.
  for (const [from, to] of [['XEXA', 'XEXB'], ['WMKK', 'WSSS']]) for (const callsign of ['XAMPLE1', 'WMW88MW', 'WWW88WW', 'XWMMWWM']) for (const words of WORDS) {
    const end = clockEnds(callsign, words, undefined, from, to);
    assert.ok(end <= 390 - right, `${callsign}, ${from} to ${to}, ${words}: the clock ends at ${end.toFixed(1)}`);
  }
  for (const words of WORDS) t.diagnostic(`WWW88WW, WMKK to WSSS, ${words}: ${clockEnds('WWW88WW', words, undefined, 'WMKK', 'WSSS').toFixed(1)}`);
});

test('on a phone "Not online yet" is said shorter: with it the clock would pass the edge', () => {
  assert.equal(netShort.notYet, 'Not online');
  assert.ok(netWords.notYet.startsWith(netShort.notYet!));
  assert.ok(clockEnds('WWW88WW', netWords.notYet, undefined, 'WMKK', 'WSSS') > 390 - right);
});

test('what is wider still takes the end of the callsign, not the clock: only the callsign gives way', () => {
  const css = onPhone(read('components/header.css'));
  assert.equal(css('.wl-header__id text-overflow'), 'ellipsis');
  assert.equal(css('.wl-header__id overflow'), 'hidden');
  // Twelve signs between the widest codes there can be: without the callsign there is room for its shortest form.
  const least = px(css('.wl-header__id min-width'));
  for (const words of WORDS) assert.ok(clockEnds('', words, undefined, 'WMMM', 'WMMW') + least <= 390 - right, words);
});

test('the size of the other widths would push it out', () => {
  const header = read('components/header.css'), larger = header.replace('font: var(--wl-type-label-strong); text-overflow', 'text-overflow');
  assert.notEqual(larger, header);
  for (const callsign of ['WMW88MW', 'WWW88WW', 'XWMMWWM']) assert.ok(clockEnds(callsign, 'Not online yet', larger) > 390, callsign);
});
