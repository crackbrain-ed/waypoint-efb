// The set of whole pages and the theme itself, without a browser: every page there is has a scene that draws it, the scenes stand on
// the data of the page, the set shows each under every sky in every theme, and every colour has its job.
import assert from 'node:assert/strict';
import { existsSync, readdirSync, readFileSync } from 'node:fs';
import { posix } from 'node:path';
import { test } from 'node:test';
import { tokens } from '../../../../../design-system/line/tools/css.mjs';
import { typeStyles } from '../../../../../design-system/line/tools/type.mjs';
import words from '../../../../../design-system/line/descriptions.json' with { type: 'json' };
import { screenStage } from '../../flightScreen.ts';
import type { Snapshot } from '../../state.ts';
import { stages } from '../../testing/copy.ts';
import { stageViews } from '../../testing/stageViews.ts';
import { pageFiles } from '../../testing/wire.ts';
import { JOBS } from './jobs.ts';
import { isPage } from './scene.ts';

const at = (path: string) => new URL(path, import.meta.url), read = (path: string) => readFileSync(at(path), 'utf8');
/** The pages of the set, and the scene of the page each of them draws. */
const SET: Record<string, string> = {
  first: 'before', ready: 'before', book: 'dispatch', file: 'dispatch', stand: 'stages', cruise: 'cruise', descent: 'stages', done: 'debrief', flows: 'flows', logbook: 'insights', settings: 'settings',
};
const THEMES = ['dark', ...[...read('../../../../../design-system/line/tokens.css').matchAll(/\[data-wl-theme="(\w+)"\]/g)].map(([, name]) => name)];

test('the set holds the main stages and the other three places, each the scene of its page under a low sun, by day and at night', () => {
  assert.deepEqual(readdirSync(at('scenes/themes')).sort(), Object.keys(SET).map((name) => `${name}.tsx`).sort());
  for (const [name, scene] of Object.entries(SET)) {
    const code = read(`scenes/themes/${name}.tsx`), from = [...code.matchAll(/from '([^']+)'/g)].map(([, path]) => path);
    assert.deepEqual(from, ['../../skies.tsx', `../${scene}.tsx`], name);
    assert.match(code, /export const views: string\[\] = TIMES;/, name);
    assert.match(code, /check = holds\(own, '\w+'\)/, name);
    assert.doesNotMatch(code, /style=|className|\d+px/, name);
  }
  assert.match(read('skies.tsx'), /TIMES: Time\[\] = \['low', 'day', 'night'\]/);
});

test('risk 3: every theme there is has its picture of every page of the set, wide and on a phone', () => {
  assert.ok(THEMES.length > 1 && read('../../../scripts/gallery.mjs').includes(`const theme of [${THEMES.map((t) => `'${t}'`).join(', ')}]`), 'the run draws every theme');
  for (const name of Object.keys(SET)) for (const theme of THEMES) for (const size of ['1280x800', '390x844']) {
    assert.ok(existsSync(at(`../../../gallery-shots/themes/${name}/low-${size}-${theme}.png`)), `${name}, ${size}, ${theme}`);
  }
});

test('every page of the set is measured word by word against what is behind it', () => {
  assert.match(read('skies.tsx'), /holds = .*\.\.\.checkPage\(\), \.\.\.\(own\?\.\(view\)/);
  assert.match(read('page.tsx'), /checkPage\(\)[^}]*readable\(\)/);
});

// ---- Risk 2: the gallery and the page drift apart

/** The scenes of whole pages that stand on no data of a page, each with the reason. */
const ALONE: Record<string, string> = {
  'no-answer': 'one sentence; pages/around/NoAnswer.test.ts draws it beside the page',
  'start-picture': 'the markup of index.html itself; gallery.test.ts holds that',
  'weather/flight': 'the weather in flight, a sample of the parts of weather/',
  'weather/foot': 'the weather in the foot, a sample of the parts of weather/',
};
type Files = Record<string, string>;
const files: Files = Object.fromEntries(pageFiles('ui/gallery/').filter(([path]) => /\.tsx?$/.test(path)));
const pages = Object.keys(files).map((path) => /^ui\/gallery\/scenes\/(.+)\.tsx$/.exec(path)?.[1] ?? '').filter((name) => name && isPage(name));
/** The files of page data a scene reads, itself or by a file of the gallery it brings in. */
function dataOf(all: Files, scene: string): string[] {
  const seen = new Set<string>(), found = new Set<string>();
  const go = (path: string) => {
    if (seen.has(path)) return;
    seen.add(path);
    for (const [, from] of (all[path] ?? '').matchAll(/from '(\.[^']+)'/g)) {
      const to = posix.join(posix.dirname(path), from), data = /design-system\/line\/scenes\/([\w-]+)\.json$/.exec(to)?.[1];
      // What a picture may show through is no page.
      if (data && data !== 'behind') found.add(data); else if (to.startsWith('ui/gallery/')) go(to);
    }
  };
  go(`ui/gallery/scenes/${scene}.tsx`);
  return [...found];
}
/** The tests of the pages: they write the data from what the page draws or from its own model, and hold the kept data to it. */
const tests = ['../../pages', '../..'].flatMap((folder) => readdirSync(at(folder), { recursive: folder.endsWith('pages') }).map(String).filter((f) => f.endsWith('.test.ts')).map((f) => read(`${folder}/${f.replaceAll('\\', '/')}`))).filter((code) => /UPDATE_SCENES|hold\('/.test(code));
const held = (data: string) => tests.some((code) => code.includes(`scenes/${data}.json`) || code.includes(`hold('${data}'`) || (/import \{[^}]*\bstageViews\b/.test(code) && data in stageViews));
const drifts = (all: Files, scenes: string[]) => scenes.filter((s) => !ALONE[s]).filter((s) => { const data = dataOf(all, s); return !data.length || !data.every(held); });

test('risk 2: every scene of a page stands on data that a test holds to that page; a scene with values of its own fails', () => {
  assert.ok(pages.length > 40 && tests.length > 10, `${pages.length} scenes, ${tests.length} tests`);
  assert.deepEqual(drifts(files, pages), []);
  assert.deepEqual(Object.keys(ALONE).filter((name) => !pages.includes(name)), []);
  const own = "import { Value } from '../../base/Value.tsx';\nexport default () => <Value wire=\"gs\" label=\"Ground speed\" figure=\"442\" />;";
  assert.deepEqual(drifts({ ...files, 'ui/gallery/scenes/planted.tsx': own }, ['planted', 'cruise']), ['planted']);
  assert.deepEqual(drifts({ ...files, 'ui/gallery/scenes/planted.tsx': "import x from '../../../../../../design-system/line/scenes/nobody.json';" }, ['planted']), ['planted'], 'data that no test holds');
});

test('every stage of a flight and every page has its scene', () => {
  const drawn = new Set<string>(Object.values(stageViews).flatMap((views) => Object.values(views as Record<string, () => unknown[]>)).map((view) => screenStage(view()[0] as Snapshot)));
  // The flight that is over is drawn by the debrief, and the one that was cut off by its own page.
  const others: Record<string, string> = { onStand: 'debrief', resume: 'resume' };
  assert.deepEqual(stages().filter((stage) => !drawn.has(stage) && !pages.includes(others[stage])), []);
  const ids = readdirSync(at('../../pages'), { withFileTypes: true }).filter((d) => d.isDirectory() && existsSync(at(`../../pages/${d.name}/page.ts`))).map((d) => d.name);
  assert.ok(ids.length > 6);
  assert.deepEqual(ids.filter((id) => !pages.includes(id === 'fly' ? 'cruise' : id)), []);
});

// ---- The theme itself

test('every colour has its job, every job a colour, every text style its words, and the scene shows them all', () => {
  const names = (set: object) => Object.keys(set).filter((k) => k.startsWith('--wl-color-')).map((k) => k.slice('--wl-color-'.length)), set = tokens(read('../../../../../design-system/line/tokens.css'));
  assert.deepEqual(Object.values(JOBS).flatMap((jobs) => Object.keys(jobs)).sort(), names(set.pc).sort());
  assert.deepEqual(names(set.light).filter((name) => !names(set.pc).includes(name)), []);
  assert.deepEqual(Object.keys(words.type.styles).sort(), Object.keys(typeStyles()).sort());
  const scene = read('scenes/Theme.tsx');
  for (const group of Object.keys(JOBS)) assert.ok(scene.includes(`'${group}'`), group);
});

// ---- Risk 3: the states of a control

test('risk 3: every control has a scene in which it is reached, and every style for the mouse or a press is drawn', () => {
  const line = '../../../../../design-system/line/', camel = (file: string) => file.slice(0, -4).replace(/(?:^|-)([a-z])/g, (_, c: string) => c.toUpperCase());
  const reached = read('scenes/Reached.tsx'), shown = (name: string, held: string) => new RegExp(`\\b${name}: \\[[^\\]]*'${held}'`).test(reached);
  const styles = readdirSync(at(`${line}components`)).map((f) => [camel(f), read(`${line}components/${f}`)] as const);
  const lacks = (all: readonly (readonly [string, string])[]) => all.flatMap(([name, css]) => ([[':hover', 'hover'], [':active', 'pressed']] as const).filter(([state, held]) => css.includes(state) && !shown(name, held)).map(([, held]) => `${name}: ${held}`));
  assert.deepEqual(lacks(styles), []);
  assert.deepEqual(lacks([['Planted', '.wl-planted:hover {}'], ['Tabs', '.wl-tabs__tab:active {}']]), ['Planted: hover', 'Tabs: pressed']);
  // A part that makes a control of its own; one that puts together others has them from there.
  const controls = pageFiles('ui/').filter(([path, code]) => /^ui\/(base|data|form|line|overlay|shell|weather)\/[A-Z]\w*\.tsx$/.test(path) && /<(button|a|input|select|textarea)\b|role="(slider|switch|option|tab|radio)"/.test(code)).map(([path]) => path.slice(path.lastIndexOf('/') + 1, -4));
  assert.ok(controls.length > 15);
  // The frame of every chart is reached in the scene of one.
  const elsewhere: Record<string, string> = { Chart: 'TrendLine' };
  const unreached = (names: string[]) => names.map((name) => elsewhere[name] ?? name).filter((name) => !shown(name, 'focus') && !/export const keys = \{ (focus|moved):/.test(files[`ui/gallery/scenes/${name}.tsx`] ?? ''));
  assert.deepEqual(unreached(controls), []);
  assert.deepEqual(unreached(['Button', 'Planted']), ['Planted']);
  assert.ok(existsSync(at('../../../gallery-shots/Reached')), 'the scene is in the picture run');
});
