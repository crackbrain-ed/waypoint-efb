// The theme sheets of Line: one static page for each theme with its colours and their jobs, the text, the parts in every
// colour with a meaning, the sky over all heights of the sun, six skies as whole pages, and the weather on the sky. Each
// value is read from tokens.css and sky.json, nothing is typed again. Every name and figure on them is invented.
//
//   node scripts/themeSheet.mjs                        writes design-system/line/theme-sheet.html and theme-sheet-light.html
//   node scripts/themeSheet.mjs --pictures <folder>    and pictures of both at three window sizes
import { mkdirSync, readFileSync, writeFileSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { tokens } from '../../../design-system/line/tools/css.mjs';
import { typeStyles } from '../../../design-system/line/tools/type.mjs';
import { skyAcross, skyAt } from '../src/sky.ts';

const line = fileURLToPath(new URL('../../../design-system/line/', import.meta.url));
const read = (path) => readFileSync(join(line, path), 'utf8');
export const SHEETS = { dark: 'theme-sheet.html', light: 'theme-sheet-light.html' };
export const SIZES = [[1392, 814], [1280, 800], [390, 844]];

/** Every colour of tokens.css and what it is for. themeSheet.test.ts holds the list against the file. */
export const JOBS = {
  'The ground and what lies on it': {
    ground: 'the page without a sky, and the inside of a stop on the line',
    panel: 'what opens over the page: a list, a dialog, a sheet',
    raised: 'a row or a button under the pointer',
    picked: 'the chosen one in a list',
    rule: 'the hairline between two rows',
    edge: 'the frame of a control, a stop still ahead, the line where ATC is not known',
    'edge-strong': 'the same frame under the pointer, and the line flown offline',
  },
  'Words': {
    text: 'what you read first, and the line where no ATC is seen',
    muted: 'labels, units, old values',
    inverse: 'the ground of Your turn, and the stop you are at',
    'on-inverse': 'words on that ground',
  },
  'Colours with a meaning': {
    accent: 'what wayPoint does, and where you are',
    'accent-strong': 'the same under the pointer',
    'on-accent': 'words on the accent',
    caution: 'look at this',
    danger: 'it failed',
    ok: 'online, done well',
  },
  'Over the page': {
    dim: 'the page behind a dialog',
    shadow: 'the one shadow, under a list that opens',
    mask: 'how the line fades at its ends; never seen itself',
  },
  'Drawings behind the words': {
    'city-far': 'the houses far away', 'city-mass': 'the houses in front', 'city-landmark': 'the building you know the city by',
    cloud: 'cloud', storm: 'the cloud of a thunderstorm', rain: 'the strokes of rain', snow: 'the dots of snow', fog: 'the bands of fog', star: 'stars at night; none in Light',
  },
  'Charts, the globe and codes': {
    chart: 'the figures of a chart', 'chart-newest': 'the newest one', 'chart-band': 'the band to aim for', 'chart-grid': 'the lines of a scale',
    sea: 'the sea on the globe', land: 'the land on the globe', 'qr-ground': 'the paper of a code to scan', 'qr-mark': 'its squares',
  },
};

/** The six whole pages: the sun's height at the left edge, in the middle and at the right edge. */
export const PAGES = [
  ['Night', [-30, -30, -30], 'The sun is 30° under the horizon.'],
  ['Twilight', [-6, -6, -6], 'The sun is 6° under the horizon.'],
  ['On the horizon', [0, 0, 0], 'The sun is on the horizon.'],
  ['Low sun', [5, 5, 5], 'The sun is 5° up.'],
  ['Day', [40, 40, 40], 'The sun is 40° up.'],
  ['Into the night', [9, 0, -9], 'The sun is 9° up at the left, on the horizon in the middle and 9° under it at the right.'],
];

const css = (colour, alpha) => (alpha === undefined ? `rgb(${colour.join(' ')})` : `rgb(${colour.join(' ')} / ${alpha})`);
const hex = (colour) => `#${colour.map((n) => n.toString(16).padStart(2, '0')).join('')}`;
const icon = (name, more = 'width="22" height="22"') => {
  const shape = read(`icons/${name}.svg`).replace(/^[\s\S]*?<svg[^>]*>|<\/svg>\s*$/g, '');
  return `<svg ${more} viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="1.6" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true">${shape}</svg>`;
};

/** The sky behind a part of the sheet, drawn by the style of the page's own sky. */
function ground(theme, heights) {
  const { left, middle, right, tone } = skyAcross(theme, heights);
  const set = { left: css(left), middle: css(middle), right: css(right), tone: css(tone), 'tone-82': css(tone, 0.82), 'tone-38': css(tone, 0.38), 'tone-0': css(tone, 0) };
  return `<div class="wl-sky-ground" style="${Object.entries(set).map(([k, v]) => `--wl-sky-ground-${k}: ${v}`).join('; ')}"><div class="wl-sky-ground__sky"></div><div class="wl-sky-ground__top"></div></div>`;
}

function colours(theme) {
  const all = tokens(read('tokens.css')), set = theme === 'light' ? { ...all.pc, ...all.light } : all.pc;
  const value = (name) => { let v = set[`--wl-color-${name}`]; while (/^var\(/.test(v)) v = set[v.slice(4, -1)]; return v; };
  return Object.entries(JOBS).map(([group, jobs]) => `<div class="wl-theme-sheet__group"><h3 class="wl-theme-sheet__name">${group}</h3>${Object.entries(jobs).map(([name, job]) =>
    `<div class="wl-theme-sheet__colour"><i class="wl-theme-sheet__swatch" style="background: var(--wl-color-${name})"></i><p>${name} <span class="wl-theme-sheet__muted">${value(name)}</span><br><span class="wl-theme-sheet__muted">${job}</span></p></div>`).join('')}</div>`).join('\n');
}

function type() {
  const styles = Object.entries(typeStyles());
  const row = ([name, { pc }]) => `<p class="wl-theme-sheet__type"><span class="wl-theme-sheet__muted">${name}, ${pc.size} px${pc.weight === 700 ? ', bold' : ''}</span><span style="font: var(--wl-type-${name})">${pc.size > 40 ? '118.300' : 'XEXA to XEXB, 1 h 12 min'}</span></p>`;
  return styles.sort((a, b) => a[1].pc.size - b[1].pc.size).map(row).join('\n');
}

const grounds = () => ['ground', 'panel', 'raised', 'picked'].map((name) => `<div class="wl-theme-sheet__ground" style="background: var(--wl-color-${name})"><p>Text on ${name}</p><p class="wl-theme-sheet__muted">Muted text on ${name}</p></div>`).join('\n');

/** The four colours with a meaning, each as a tag, a sentence and a mark. Red and green have no tag among the parts: the tag's frame, in their colour. */
const MEANINGS = [
  ['ok', 'Online', 'Online as XAMPLE1.', 'check'], ['caution', 'Moderate', 'Moderate turbulence in 40 NM.', 'turbulence'],
  ['danger', 'Failed', 'The example app didn\'t start.', 'failed'], ['accent', 'Filing', 'Filing the flight plan.', 'plane'],
];
const meanings = () => MEANINGS.map(([name, word, sentence, sign]) => {
  const tag = name === 'caution' ? `<span class="wl-tag" data-tone="caution">${word}</span>` : `<span class="wl-tag" style="border-color: var(--wl-color-${name}); color: var(--wl-color-${name})">${word}</span>`;
  const tone = { caution: 'caution', danger: 'failed' }[name];
  return `<div class="wl-theme-sheet__meaning"><p class="wl-theme-sheet__muted">${name}</p><p>${tag}</p><p style="color: var(--wl-color-${name})">${icon(sign)}</p><p class="wl-sentence"${tone ? ` data-tone="${tone}"` : ` style="color: var(--wl-color-${name})"`}><span class="wl-sentence__words">${sentence}</span></p></div>`;
}).join('\n');

const BUTTONS = `<p><button class="wl-button" type="button">Dispatch</button></p>
<p><button class="wl-button wl-button--quiet" type="button">Stay online</button></p>
<p><button class="wl-button wl-button--link" type="button">Open the notice</button></p>
<p><button class="wl-button" type="button" disabled>Not yet</button></p>
<p><span class="wl-tag" data-tone="turn">Your turn</span> <span class="wl-tag">plan</span> <span class="wl-tag" data-tone="muted">can't tell</span></p>`;

/** One column for each whole degree, so what is seen is what the page draws, not a gradient of its own. */
function strip(theme) {
  const degrees = Array.from({ length: 91 }, (_, i) => i - 30), said = [-18, -9, -4, 0, 5, 12, 40];
  const row = (what) => `<div class="wl-theme-sheet__strip">${degrees.map((sun) => `<i style="background: ${css(skyAt(theme, sun)[what])}"></i>`).join('')}</div>`;
  const at = (sun) => ((sun + 30.5) / 91 * 100).toFixed(2);
  return `<p class="wl-theme-sheet__muted">The sky</p>${row('sky')}<p class="wl-theme-sheet__muted">The tone over it, from the top</p>${row('ground')}
<div class="wl-theme-sheet__scale">${said.map((sun) => `<span style="left: ${at(sun)}%">${sun}°</span>`).join('')}</div>
<div class="wl-theme-sheet__stops">${said.slice(0, 6).map((sun) => `<p>${sun}° <span class="wl-theme-sheet__muted">${hex(skyAt(theme, sun).sky)}</span></p>`).join('')}</div>`;
}

/** The line in its looks, with tokens only: the part itself is a component. Places are shares of the width. */
function flightLine() {
  const y = 64, path = (from, to, kind) => `<line class="wl-theme-sheet__path wl-theme-sheet__path--${kind}" x1="${from}%" x2="${to}%" y1="${y}" y2="${y}"/>`;
  const word = (x, row, kind, words) => `<text class="wl-theme-sheet__word wl-theme-sheet__word--${kind}" x="${x}%" y="${y + 30 + row * 20}">${words}</text>`;
  return `<svg class="wl-theme-sheet__line" width="100%" height="124" role="img" aria-label="The line: flown, flown offline, ATC online, turbulence, no ATC seen online, ATC not known">
${path(0, 13, 'flown')}${path(13, 23, 'away')}${path(23, 34, 'flown')}${path(62, 80, 'none')}${path(80, 100, 'unknown')}
<svg x="34%" width="16%" height="124"><line class="wl-theme-sheet__path wl-theme-sheet__path--ahead" x1="32" x2="100%" y1="${y}" y2="${y}"/></svg>
<svg x="50%" width="12%" y="${y - 10}" height="20" overflow="hidden"><path class="wl-theme-sheet__path wl-theme-sheet__path--caution" d="M0 10${'q7-9 14 0t14 0'.repeat(14)}"/></svg>
<svg x="34%" y="${y - 12}" width="24" height="24" overflow="visible" class="wl-theme-sheet__plane"><g transform="translate(4 0) rotate(45 12 12)">${icon('plane', 'width="24" height="24"')}</g></svg>
<line class="wl-theme-sheet__tick" x1="42%" x2="42%" y1="${y - 40}" y2="${y + 8}"/>
<text class="wl-theme-sheet__word wl-theme-sheet__word--text" x="42%" dx="8" y="${y - 32}" style="text-anchor: start">XEXC Control</text><text class="wl-theme-sheet__word wl-theme-sheet__word--muted" x="42%" dx="8" y="${y - 14}" style="text-anchor: start">132.850 likely</text>
${word(6.5, 0, 'text', 'Flown')}${word(18, 1, 'muted', 'Offline')}${word(43.5, 0, 'text', 'ATC online')}${word(56, 1, 'caution', 'Turbulence')}${word(71, 0, 'text', 'No ATC seen')}${word(90, 1, 'muted', 'Not known')}
</svg>`;
}

const page = (theme, [name, heights, says], i) => `<section class="wl-theme-sheet__page" id="sky-${i + 1}" aria-label="${name}">
${ground(theme, heights)}
<div class="wl-theme-sheet__on">
<div><h2 class="wl-theme-sheet__title">${name}</h2><p class="wl-theme-sheet__muted">${says}</p></div>
<div><p class="wl-theme-sheet__value">412 <span class="wl-theme-sheet__unit">NM to go</span></p><p>XAMPLE1, XEXA to XEXB</p><p class="wl-theme-sheet__muted">Arrives at 19:42Z, 6 min early</p><p class="wl-sentence" data-tone="caution">${icon('turbulence')}<span class="wl-sentence__words">Moderate turbulence in 40 NM.</span></p></div>
${flightLine()}
<div class="wl-theme-sheet__ends"><div><p>XEXA</p><p class="wl-theme-sheet__muted">Wind 240° 8 kt, few clouds</p></div><div><p>XEXB</p><p class="wl-theme-sheet__muted">Wind 190° 12 kt, rain</p></div></div>
</div></section>`;

const SOFT = [20, 15, 11, 7, 4, 1], CLOUD = 'M24 58C10 58 8 42 22 40C22 28 38 24 46 32C52 14 82 12 88 28C98 20 114 26 114 38C130 36 134 58 118 58Z';
const soft = (kind, where) => `<g transform="${where}">${SOFT.map((n) => `<path class="wl-conditions__${kind}" stroke-width="${n}" d="${CLOUD}"/>`).join('')}</g>`;
/** One condition as a still picture, in the tones and strengths of the page's own drawing. */
function condition(kind) {
  let shapes = '';
  if (kind === 'fog') shapes = [[4, 178, 34], [52, 238, 56], [0, 200, 78], [66, 232, 98]].flatMap(([from, to, y]) => SOFT.map((_, i) => `<path class="wl-conditions__fog" stroke-width="${3 + i * 3}" d="M${from + 9 + i * 9} ${y}H${to - 9 - i * 9}"/>`)).join('');
  else {
    shapes = soft('cloud', 'translate(104 -2) scale(1 .85)') + soft(kind === 'storm' ? 'storm' : 'cloud', 'scale(1.25 1)');
    if (kind !== 'cloud') for (let i = 0; i < 18; i++) {
      const x = 28 + i * 11.5, y = 74 + (i * 29) % 40;
      shapes += kind === 'snow' ? `<circle class="wl-conditions__snow" cx="${x}" cy="${y + 2}" r="3"/>` : `<line class="wl-conditions__rain" x1="${x}" x2="${x - 5}" y1="${y}" y2="${y + 14}"/>`;
    }
  }
  return `<svg class="wl-conditions" viewBox="0 0 240 124" aria-hidden="true">${shapes}</svg>`;
}
const WEATHER = [['cloud', 'Cloud'], ['rain', 'Rain'], ['snow', 'Snow'], ['fog', 'Fog'], ['storm', 'Thunderstorm']];
const weather = (theme) => [[-30, 'At night'], [0, 'The sun on the horizon'], [40, 'By day']].map(([sun, when]) => `<div class="wl-theme-sheet__weather">${ground(theme, [sun, sun, sun])}<div class="wl-theme-sheet__on"><p>${when}</p><div class="wl-theme-sheet__conditions">${WEATHER.map(([kind, word]) =>
  `<div class="wl-theme-sheet__condition">${condition(kind)}<p>${word}<br><span class="wl-theme-sheet__muted">Wind 190° 12 kt</span></p></div>`).join('')}</div></div></div>`).join('\n');

const part = (title, says, inside, kind) => `<section class="wl-theme-sheet__part"><h2 class="wl-theme-sheet__title">${title}</h2><p class="wl-theme-sheet__muted">${says}</p>\n<div class="wl-theme-sheet__${kind}">\n${inside}\n</div></section>`;

/** The whole page of a theme. It has no script and loads line.css and nothing else; its layout stands in it. */
export function sheet(theme) {
  const name = theme === 'light' ? 'Light' : 'Dark';
  return `<!DOCTYPE html>
<!-- Written by src/web/scripts/themeSheet.mjs from tokens.css and sky.json. Not part of the program. -->
<html lang="en" data-wl-theme="${theme}" data-wl-motion="still">
<head><meta charset="utf-8"><meta name="viewport" content="width=device-width, initial-scale=1"><title>${name}: the theme sheet</title>
<link rel="stylesheet" href="line.css">
<style>
${readFileSync(new URL('themeSheet.css', import.meta.url), 'utf8').replaceAll('\r\n', '\n')}</style></head>
<body class="wl-root"><main class="wl-theme-sheet">
<h1 class="wl-theme-sheet__head">${name}</h1>
${part('The sky by the sun\'s height', 'From 30° under the horizon to 60° above it. The six figures are the stops; between them the colour is mixed evenly.', strip(theme), 'sky')}
${part('Words, grounds and meanings', 'Every colour with a meaning also has a word or a sign.', `<div class="wl-theme-sheet__grounds">${grounds()}</div>\n<div>${meanings()}</div>\n<div class="wl-theme-sheet__buttons">${BUTTONS}</div>`, 'parts')}
${part('Text', 'One typeface, B612, regular and bold.', type(), 'types')}
${part('Colours and their jobs', 'Every colour of the theme.', colours(theme), 'colours')}
${part('Weather on the sky', 'As quiet as the words over it need.', weather(theme), 'weathers')}
${PAGES.map((one, i) => page(theme, one, i)).join('\n')}
</main></body></html>
`;
}

async function pictures(folder) {
  const { startEdge } = await import('./edge.mjs');
  mkdirSync(folder, { recursive: true });
  const { page: edge, stop } = await startEdge({ args: ['--disable-gpu', '--disable-lcd-text', '--force-color-profile=srgb', '--allow-file-access-from-files'] });
  let wide = 0;
  try {
    for (const theme of Object.keys(SHEETS)) for (const [width, height] of SIZES) {
      await edge.size(width, height, width < 700);
      await edge.go(pathToFileURL(join(line, SHEETS[theme])).href);
      await edge.evaluate('document.fonts.ready.then(() => true)');
      const at = await edge.evaluate(`({ wide: document.documentElement.scrollWidth, high: document.getElementById('sky-1').offsetTop, pages: [...document.querySelectorAll('.wl-theme-sheet__page')].map((p) => [p.offsetTop, p.offsetHeight]) })`);
      if (at.wide > width) { wide++; console.log(`FAIL ${theme} ${width}x${height}: the sheet is ${at.wide} px wide`); }
      const shot = async (name, y, high) => writeFileSync(join(folder, `${theme}-${width}-${name}.png`), Buffer.from((await edge.send('Page.captureScreenshot', { format: 'png', captureBeyondViewport: true, clip: { x: 0, y, width, height: high, scale: 1 } })).data, 'base64'));
      await shot('sheet', 0, at.high);
      for (const [i, [y, high]] of at.pages.entries()) await shot(`sky-${i + 1}-${PAGES[i][0].toLowerCase().replaceAll(' ', '-')}`, y, high);
    }
  } finally { await stop(); }
  if (wide) process.exitCode = 1;
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  for (const theme of Object.keys(SHEETS)) writeFileSync(join(line, SHEETS[theme]), sheet(theme));
  const i = process.argv.indexOf('--pictures');
  if (i > 0) await pictures(resolve(process.argv[i + 1] ?? 'theme-sheet-shots'));
}
