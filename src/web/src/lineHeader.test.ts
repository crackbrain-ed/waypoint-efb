// The header of Line on a phone 390 px wide: callsign, route, online state and clock stand in one line that never
// breaks, so a wide callsign pushes the clock to the right. Worked out from the styles and the font files themselves.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import postcss, { type AtRule } from 'postcss';
import { textWidth } from '../scripts/glyphs.mjs';
import { netWords } from './stage/net.ts';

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

/** Where the clock ends when nothing is left between it and the online state, in px from the left edge. */
function clockEnds(callsign: string, words: string, header = read('components/header.css'), from = 'XEXA', to = 'XEXB') {
  const css = onPhone(header), font = css('.wl-header font'), gap = px(css('.wl-header gap'));
  const route = wide(from, font, true) + wide(' to ', font) + wide(to, font, true);
  const state = px(net('.wl-net-state__mark width')) + px(net('.wl-net-state gap')) + wide(words, font, words.endsWith(' lost'));
  return px('var(--wl-space-page)') + wide(callsign, css('.wl-header__id font')) + route + state + wide('09:50Z', font, true) + 3 * gap;
}

const WORDS = [...Object.values(netWords).map((w) => w.replace('{network}', 'VATSIM')), 'Away, offline'];

test('on a phone the clock stays on the screen beside a wide callsign of an airline or an aircraft', (t) => {
  // Three letters, two figures, two letters; and a registration. "Not online yet" is the longest state.
  // Not held here, and past the edge: seven times W, and a wide callsign between two wide airports.
  for (const callsign of ['XAMPLE1', 'WMW88MW', 'WWW88WW', 'XWMMWWM']) for (const words of WORDS) {
    const end = clockEnds(callsign, words);
    assert.ok(end <= 390, `${callsign}, ${words}: the clock ends at ${end.toFixed(1)}`);
  }
  for (const words of ['Not online yet', 'Away, offline']) for (const callsign of ['WMW88MW', 'WWW88WW', 'XWMMWWM', 'WWWWWWW']) t.diagnostic(`${callsign}, ${words}: ${clockEnds(callsign, words).toFixed(1)}`);
});

test('the size of the other widths would push it out', () => {
  const header = read('components/header.css'), larger = header.replace('.wl-header__id { font: var(--wl-type-label-strong); }', '');
  assert.notEqual(larger, header);
  for (const callsign of ['WMW88MW', 'WWW88WW', 'XWMMWWM']) assert.ok(clockEnds(callsign, 'Not online yet', larger) > 390, callsign);
});
