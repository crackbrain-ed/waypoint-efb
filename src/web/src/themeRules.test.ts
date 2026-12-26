// The theme rules of Line (design-system/line/theme-rules.json) that a machine can see in the styles: one glance per rule,
// each with a style that breaks it and the same style put right.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { check } from '../../../design-system/line/tools/rules.mjs';

const line = new URL('../../../design-system/line/', import.meta.url);
const read = (path: string) => readFileSync(new URL(path, line), 'utf8');
const rules = JSON.parse(read('theme-rules.json'));
const files: Record<string, string> = {};
for (const f of ['line.css', 'tokens.css', 'fonts.css', 'base.css', ...['components', 'pages'].flatMap((d) => readdirSync(new URL(`${d}/`, line)).map((f) => `${d}/${f}`))]) files[f] = read(f);
const components = readdirSync(new URL('components/', line)).map((f) => f.replace(/\.css$/, ''));

/** What the rules say of a style planted into a component's file, beyond what they say of the file as it is. */
const plant = (css: string, component = 'value') => {
  const file = `components/${component}.css`;
  return (check({ ...files, [file]: `${files[file] ?? ''}\n@layer wl-components { ${css} }` }, rules) as string[]).filter((said) => said.startsWith(file));
};

test('TH1 to TH14 stand in the list, each once, in words', () => {
  assert.deepEqual(rules.rules.map((r: { id: string }) => r.id), Array.from({ length: 14 }, (_, i) => `TH${i + 1}`));
  for (const r of rules.rules) assert.ok(r.rule && r.by, r.id);
});

test('the styles of Line keep the theme rules', () => {
  assert.deepEqual(check(files, rules), []);
});

for (const [id, broken, right, component] of [
  ['TH2', '.wl-value { background: linear-gradient(transparent, currentColor); }', '.wl-value { background: currentColor; }'],
  ['TH5', '.wl-value { backdrop-filter: none; }', '.wl-value { opacity: .5; }'],
  ['TH5', '.wl-value { filter: none; }', '.wl-value { opacity: .5; }'],
  ['TH5', '.wl-popover { box-shadow: 0 0 var(--wl-space-4) var(--wl-color-shadow); }', '.wl-popover { box-shadow: 0 0 var(--wl-space-3) var(--wl-color-shadow); }', 'popover'],
  ['TH5', '.wl-popover { box-shadow: 0 0 var(--wl-space-3) var(--wl-color-accent); }', '.wl-popover { box-shadow: none; }', 'popover'],
  ['TH6', '.wl-button { border-radius: var(--wl-radius-round); }', '.wl-button { border-radius: var(--wl-radius-m); }', 'button'],
  ['TH11', '.wl-value { background: var(--wl-color-accent); }', '.wl-value { color: var(--wl-color-accent); }'],
  ['TH13', '.wl-value { border: var(--wl-size-hair) solid var(--wl-color-rule); }', '.wl-value { border: 0; }'],
  ['TH13', '.wl-value { outline: var(--wl-size-hair) solid var(--wl-color-rule); }', '.wl-value { outline: none; }'],
] as const) {
  test(`${id}: ${broken} is refused, ${right} is not`, () => {
    assert.ok(plant(broken, component).some((said) => said.includes(id)), 'refused');
    assert.deepEqual(plant(right, component), []);
  });
}

test('TH8: no component is a card, a tile or a grid of panels', () => {
  for (const name of ['card', 'card-grid', 'panel-grid', 'tile']) assert.ok(plant('', name).some((said) => said.includes('this name is not in the system')), name);
  // The lock's own panel is a thing of its own, not a card among others.
  assert.deepEqual(components.filter((name) => /(^|-)(card|tile|grid)s?$/.test(name)), ['day-grid', 'lock-card', 'value-grid']);
});

test('the lists of what a component may do name only components that exist', () => {
  const nobody = (names: string[]) => names.filter((name) => !components.includes(name));
  for (const list of ['gradient', 'round', 'accentGround', 'frame', 'caution', 'danger', 'shadow', 'repeats']) assert.deepEqual(nobody(rules[list]), [], list);
  assert.deepEqual(nobody(['button', 'card']), ['card']);
  // And only those that need it: without the entry the styles break the rule.
  const needless = (list: string, names: string[]) => names.filter((name) => !check(files, { ...rules, [list]: names.filter((n) => n !== name) }).length).map((name) => `${list}: ${name}`);
  for (const list of ['gradient', 'round', 'accentGround', 'frame', 'caution', 'danger', 'shadow', 'repeats']) assert.deepEqual(needless(list, rules[list]), []);
  assert.deepEqual(needless('round', [...rules.round, 'value']), ['round: value']);
});

test('TH2: the city and the line fade with a mask, and only the sky is painted with a gradient', () => {
  const painted: string[] = [];
  for (const [file, css] of Object.entries(files)) for (const [, name] of css.replace(/\/\*[\s\S]*?\*\//g, '').matchAll(/([\w-]+)\s*:[^;{}]*gradient\(/g)) painted.push(`${file} ${name}`);
  assert.deepEqual([...new Set(painted)].sort(), ['components/city-backdrop.css mask-image', 'components/line.css mask-image', 'components/sky-ground.css background']);
});
