// One part of the views: held to its kept list and to the maps. UPDATE_SCENES=1 writes the list anew.
import assert from 'node:assert/strict';
import { mkdirSync, readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { test } from 'node:test';
import { activities } from '../wire/activities.ts';
import { presses } from '../wire/presses/index.ts';
import { values } from '../wire/values/index.ts';
import { deviceWrong, rowless, type Scene } from './coverage.ts';
import { document } from './dom.ts';
import { drawnOf, insightIds, listOf, tabOf } from './drawn.ts';
import { file } from './wire.ts';

const SIZES = ['title', 'call', 'ask', 'word', 'figure'], styles = readdirSync(new URL('../../../../design-system/line/', import.meta.url), { recursive: true, encoding: 'utf8' }).map((f) => f.replaceAll('\\', '/'))
  .filter((f) => /^(components|pages)\//.test(f) && f.endsWith('.css')).map((f) => file(`design-system/line/${f}`)).join('\n').replace(/\/\*[^]*?\*\//g, '');
const large = [...styles.matchAll(/([^{};]+)\{[^{}]*?\bfont: var\(--wl-type-(title|call|ask|word|figure)\)/g)].map((m) => ({ of: m[1].trim(), size: SIZES.indexOf(m[2]) })).filter((r) => !r.of.includes('::'));
/** What is written largest in the open part of a page, and it is no score. */
export const firstWrong = ({ name, markup }: Scene): string[] => {
  const page = document.createElement('div');
  page.innerHTML = markup;
  const sizes = new Map<Element, number>();
  for (const { of, size } of large) for (const e of page.querySelectorAll(`[role="tabpanel"] :is(${of})`)) sizes.set(e, Math.max(size, sizes.get(e) ?? 0));
  const top = [...sizes].filter(([, size]) => size === Math.max(...sizes.values())).map(([e]) => e);
  return [...(top.length > 1 ? [`${name}: as large as each other: ${top.map((e) => e.textContent).join(' | ')}`] : []), ...top.filter((e) => /score/i.test(`${e.textContent} ${e.className}`)).map((e) => `${name}: a score stands first: ${e.textContent}`)];
};

/** Draws the scenes of these files of covered/. The names stand in the part's own file, where wire/coverage.test.ts reads that none is left out. */
export async function part(name: string, files: string[]): Promise<void> {
  const scenes: Scene[] = [], maps = { values, presses, activities };
  for (const from of files) scenes.push(...await ((await import(`./covered/${from}.ts`)) as { default: () => Promise<Scene[]> }).default());

  test(`risk 1: ${name} draws what its list says, every press where it may stand, and nothing without a row`, () => {
    const now = drawnOf(scenes, insightIds()), list = listOf(name);
    if (process.env.UPDATE_SCENES) { mkdirSync(new URL('./', list), { recursive: true }); writeFileSync(list, `${JSON.stringify(now, null, 1)}\n`); }
    assert.deepEqual(now, JSON.parse(readFileSync(list, 'utf8')), 'write it anew with UPDATE_SCENES=1');
    assert.deepEqual(deviceWrong(maps, scenes), []);
    assert.deepEqual(rowless(maps, now), []);
  });

  test(`risk 3: on every page of ${name} with tabs one thing stands first, and never a score`, () => {
    assert.ok(large.length > 12, `${large.length} sizes`);
    assert.deepEqual(scenes.filter((s) => tabOf(s.markup) !== null).flatMap(firstWrong), []);
  });
}
