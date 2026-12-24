// The design system Line (design-system/line) goes through the tablet's own conversion, before any page loads it: a style
// the tablet's browser can't show fails here, with its file, its line and the rule it breaks.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { JSDOM } from 'jsdom';
import postcss from 'postcss';
import { fine } from '../../../design-system/line/tools/planted.mjs';
import { convert, known, split } from './convert.mjs';

const line = new URL('../../../design-system/line/', import.meta.url);
const read = (path: string) => readFileSync(new URL(path, line), 'utf8');
const sentences = new Map((JSON.parse(read('tablet-rules.json')).rules as { id: string; rule: string }[]).map((r) => [r.id, r.rule]));

type Files = Record<string, string>;
const IMPORT = /@import\s+"([^"]+)";/g;
/** line.css and every file it imports, in its order. */
const files: Files = { 'line.css': read('line.css') };
for (const [, file] of files['line.css'].matchAll(IMPORT)) files[file] = read(file);
/** One style sheet of them all, as the page's build makes it. */
const whole = (all: Files) => Object.values(all).join('\n').replace(IMPORT, '');

/** The selector of a rule; a rule in a rule as convert.mjs writes it out. */
function selector(rule: any): string {
  let up = rule.parent;
  while (up && up.type !== 'rule') up = up.parent;
  const own = rule.selector.replace(/\s+/g, ' ');
  if (!up) return own;
  const parent = `:is(${selector(up)})`;
  return split(own).map((s) => (s.includes('&') ? s.replaceAll('&', parent) : `${parent} ${s}`)).join(', ');
}
/** The way to a rule or a declaration, in the words convert.mjs names it with. */
function way(node: postcss.Node) {
  const steps: string[] = [];
  let last = '';
  for (let p = (node.type === 'decl' ? node.parent : node) as any; p && p.type !== 'root'; p = p.parent) {
    if (p.type !== 'rule') steps.unshift(`@${p.name} ${p.params}`);
    else if (!last) steps.unshift(last = selector(p));
  }
  const first = (node as any).first?.selector;
  if (node.type === 'atrule' && first) steps.push(first);
  return { steps, last, decl: node.type === 'decl' ? `${(node as postcss.Declaration).prop}: ${(node as postcss.Declaration).value}` : '' };
}
/** Where it stands: the same words; or else the same selector with the same value, the selector alone, or the declaration alone, as the conversion may have changed the rest. */
function where(place: string, all: Files) {
  const nodes = Object.entries(all).flatMap(([file, text]) => {
    const list: { at: string; whole: string; decl: string; last: string }[] = [];
    postcss.parse(text).walk((n) => {
      if (n.type === 'comment') return;
      const { steps, last, decl } = way(n), rule = steps.join(' { ');
      list.push({ at: `${file}:${n.source!.start!.line}`, whole: decl ? `${rule} { ${decl} }` : rule, decl, last });
    });
    return list;
  });
  const steps = place.replace(/ \}$/, '').split(' { '), value = steps.at(-1)!.replace(/^[\w-]+: /, '');
  type Found = (typeof nodes)[number];
  for (const same of [(n: Found) => n.whole === place, (n: Found) => n.last === steps.at(-2) && n.decl.includes(value), (n: Found) => !n.decl && n.last === steps.at(-2), (n: Found) => n.decl === steps.at(-1)]) {
    const found = nodes.filter(same);
    if (found.length) return [...new Set(found.map((n) => n.at))].join(', ');
  }
  return 'line.css';
}
/** The rule of tablet-rules.json that a refusal belongs to. */
function ruleOf(why: string, place: string) {
  if (/\bsubgrid\b/.test(place)) return 'TR1';
  if (/:has\(/.test(why)) return 'TR5';
  if (why.startsWith('animation-iteration-count') || why.startsWith('this value') && /\binfinite\b/.test(place)) return 'TR3';
  if (!why.endsWith('has no conversion') && /(?<![\w-])(min|max|clamp)\(/.test(place)) return 'TR2';
  return 'TR12';
}

/** What the conversion refuses: file and line, the rule and its sentence, and the conversion's own words. */
function refused(all: Files): string[] {
  try { convert(whole(all)); } catch (e) {
    const [, ...list] = (e as Error).message.split('\n  - ');
    if (!list.length) throw e;
    return list.map((one) => {
      const [why, place] = one.split(/\n\s+/), id = ruleOf(why, place);
      return `${where(place, all)} ${id} ${sentences.get(id)}\n    ${why}: ${place}`;
    });
  }
  return [];
}
/** The same with a style at the end of a file; the style stands on the line that is given back. */
function planted(css: string, file = 'components/button.css') {
  const text = `${files[file].trimEnd()}\n${css}\n`;
  return { found: refused({ ...files, [file]: text }), at: `${file}:${text.trimEnd().split('\n').length}` };
}

test('all of Line converts for the tablet', () => {
  const there = (readdirSync(line, { recursive: true }) as string[]).filter((f) => f.endsWith('.css')).map((f) => f.replaceAll('\\', '/'));
  assert.deepEqual(Object.keys(files).sort(), there.sort(), 'every style file is imported by line.css');
  assert.ok(there.length > 70, `${there.length} files`);
  assert.deepEqual(refused(files), []);
  const { css } = convert(whole(files));
  assert.match(css, /\.wl-button\b/);
  assert.doesNotMatch(css, /@layer|@import|:(?:has|is|where)\(|[\s;{(,](?:min|max|clamp|env|color-mix|light-dark)\(|\binfinite\b/, 'nothing is left for a newer browser, and nothing repeats without end');
});

/** [rule, what the tablet can't show, the same put right, words of the message] */
const samples: [id: string, bad: string, good: string, says: string][] = [
  ['TR1', '.wl-button { grid-template-columns: subgrid; }', '.wl-button { grid-template-columns: 1fr auto; }', 'grid-template-columns: subgrid'],
  ['TR2', '.wl-button { width: 20px; width: min(5vw, 3em); }', '.wl-button { width: 20px; width: min(5vw, 48px); }', 'width: min(5vw, 3em)'],
  ['TR2', '.wl-button { padding: 0; padding: min(5%, 20px); }', '.wl-button { padding: 0; padding: min(5vw, 20px); }', 'a percentage in min()'],
  ['TR3', '.wl-button { animation-iteration-count: infinite; }', '.wl-button { animation: wl-button 1s 2; }', 'animation-iteration-count: infinite'],
  ['TR3', '.wl-button { --wl-button-turn: wl-button 1s infinite; }', '.wl-button { animation: wl-button 1s infinite; }', '--wl-button-turn'],
  ['TR5', '.wl-button:has(.wl-button__a:has(.wl-button__b)) { opacity: 1; }', '.wl-button:has(.wl-button__a .wl-button__b) { opacity: 1; }', ':has() in :has()'],
  ['TR5', '.wl-button:has(.wl-button__a:hover) { opacity: 1; }', '.wl-button:has(.wl-button__a) { opacity: 1; }', ':hover'],
  ['TR12', '.wl-button { aspect-ratio: 16 / 10; }', '.wl-button { height: 0; padding-top: 62.5%; }', 'aspect-ratio has no conversion'],
  ['TR12', '.wl-button { align-items: last baseline; }', '.wl-button { align-items: baseline; }', 'align-items: last baseline'],
  // The conversion changes the words before it refuses them; the place is still found.
  ['TR12', '.wl-button { inset: 0 5cqw; }', '.wl-button { inset: 0 5vw; }', 'the unit cqw'],
  // A rule in a rule is written out by the conversion.
  ['TR12', '.wl-button { .wl-button__a { aspect-ratio: 1; } }', '.wl-button { .wl-button__a { height: 0; } }', 'aspect-ratio: 1'],
  ['TR12', '.wl-button { &:hover, .wl-button__a { @media (max-width: 700px) { inset: 0 5cqw; } } }', '.wl-button { &:hover, .wl-button__a { @media (max-width: 700px) { inset: 0 5vw; } } }', 'the unit cqw'],
  ['TR12', '@supports (gap: 1px) { .wl-button { opacity: 1; } }', '@media (max-width: 700px) { .wl-button { opacity: 1; } }', '@supports has no conversion'],
];
test('each rule finds what breaks it, names the file, the line and the rule, and lets the repaired style pass', () => {
  for (const [id, bad, good, says] of samples) {
    const { found, at } = planted(`@layer wl-components { ${bad} }`);
    assert.ok(found.length > 0, `${bad} is refused`);
    for (const one of found) assert.ok(one.startsWith(`${at} ${id} ${sentences.get(id)}\n`), `${bad}\n${one}`);
    assert.ok(found.some((one) => one.includes(says)), `${says}\n${found.join('\n')}`);
    assert.deepEqual(planted(`@layer wl-components { ${good} }`).found, [], good);
  }
  const two = planted('@layer wl-components { .wl-button { aspect-ratio: 1; }\n.wl-button { display: contents; } }').found.map((one) => one.split(' ')[0]);
  const last = files['components/button.css'].trimEnd().split('\n').length;
  assert.deepEqual(two, [`components/button.css:${last + 1}`, `components/button.css:${last + 2}`], 'all at once, each with its own line');
});

test('ordinary styles pass', () => {
  assert.ok(fine.length > 3);
  for (const css of fine) assert.deepEqual(planted(`@layer wl-components { ${css} }`).found, [], css);
});

/** Which lines of a value float, and which stand below a float, by the converted styles: a row of values stands on the first line that does not float. */
function lines(css: string, html: string) {
  const { window } = new JSDOM(`<!doctype html><style>${css}</style><body class="wl-root">${html}</body>`);
  const list = [...window.document.body.firstElementChild!.children].map((e) => { const s = window.getComputedStyle(e); return `${s.getPropertyValue('float') === 'left' ? 'floats' : 'stands'}${s.getPropertyValue('clear') === 'left' ? ' below' : ''}`; });
  window.close();
  return list;
}
test('a row of values stands on the last line of each, and a line alone keeps its height', () => {
  const { css } = convert(whole(files)), value = (block: string, ...parts: string[]) => `<div class="wl-${block}">${parts.map((p) => `<span class="wl-${block}__${p}">x</span>`).join('')}</div>`;
  for (const [html, want] of [
    [value('value', 'label', 'figure'), ['floats', 'stands below']],
    [value('value', 'label', 'sign'), ['floats', 'stands below']],
    [value('value', 'label', 'figure', 'next'), ['floats', 'floats below', 'stands below']],
    [value('value', 'label'), ['stands']],
    [value('lead-value', 'label', 'figure'), ['floats', 'stands below']],
    [value('lead-value', 'label'), ['stands']],
  ] as [string, string[]][]) assert.deepEqual(lines(css, html), want, html);
});

/** The groups of known.json that don't say where their names are from: seen in the sim with the date, or likely with the reason. */
const withoutSource = (lists: Record<string, { source?: string }[]>) => Object.entries(lists).flatMap(([list, groups]) => groups
  .filter(({ source = '' }) => !/^(seen in the sim, \d{1,2} [A-Z][a-z]{2} \d{4}: \S+|likely\b[^:]*: \S+ \S+)/.test(source)).map((g) => `${list}: ${JSON.stringify(g)}`));
test('what the tablet\'s browser is said to know has its source', () => {
  assert.deepEqual(withoutSource(known.styles), []);
  for (const source of [undefined, '', 'likely', 'known', 'seen in the sim', 'for the test']) assert.equal(withoutSource({ properties: [{ source }] }).length, 1, String(source));
  assert.deepEqual(withoutSource({ properties: [{ source: 'seen in the sim, 22 Dec 2026: the browser test' }, { source: 'likely: older than that browser' }] }), []);
});

test('a text that looks like code is only a text', () => {
  const code = '${globalThis.ran = 1}', was = sentences.get('TR1')!;
  sentences.set('TR1', code);
  try {
    const { found } = planted(`.wl-button { grid-template-columns: subgrid; --wl-button-x: "${code}"; }`);
    assert.ok(found[0].includes(`TR1 ${code}\n`), found[0]);
  } finally { sentences.set('TR1', was); }
  assert.ok(!('ran' in globalThis));
});
