// The parts of a page stand on shared lines (design-system/line/README.md, "Alignment"). Here is what the source tells of it: a page of
// Line puts nothing beside a line with a number of its own, and the marks the measuring reads say a place and nothing else.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { join } from 'node:path';
import { test } from 'node:test';
import { fileURLToPath } from 'node:url';
import postcss from 'postcss';

const line = fileURLToPath(new URL('../../../../design-system/line/', import.meta.url)), src = fileURLToPath(new URL('..', import.meta.url));

/** The columns that take the width of what is in them, though nothing under or over them lines up with it, each with its reason. */
const COLUMNS: Record<string, string> = {
  '.wl-page-before__ask': 'a sentence and its press, alone in their row',
  '.wl-page-before__under': 'on a phone: links side by side, alone in their row',
  '.wl-page-events__read': 'words and the press after them, alone in their row',
  '.wl-page-first__pins': 'two codes side by side, alone in their row',
  '.wl-page-first__go': 'the presses under a question, alone in their row',
  '.wl-page-flows__pick': 'the flow in use and its press, alone in their row',
  '.wl-page-flows__adds': 'a press and what it does, alone in their row',
  '.wl-page-insights-aircraft__figures': 'values as wide as their words; the page gets a new layout in 1.0.16',
  '.wl-page-insights-focus__presses': 'the presses under a goal, alone in their row',
  '.wl-page-insights__read': 'a sign and its words',
  '.wl-page-insights-airports__values': 'values as wide as their words, alone in their row',
  '.wl-page-insights__figures': 'values as wide as their words, alone in their row',
  '.wl-page-logbook__lead': 'a figure and the sentence on its line, alone in their row',
  '.wl-page-logbook__facts': 'values as wide as their words, alone in their row',
  '.wl-page-logbook__reading': 'the ring and its words, alone in their row',
};
const BESIDE = /^(margin|padding|inset)(-(left|right|inline|inline-start|inline-end))?$|^(left|right|gap|column-gap|text-indent)$/;
/** What is after the last flexible column ends at the edge: a press there may be as wide as its words. */
const atTheEnd = (columns: string) => /^(var\(--wl-[\w-]+\) )?minmax\(0, 1fr\)( (auto|max-content))+$/.test(columns);

/** The offences of one page's styles, and which of the exceptions it uses. */
function offences(css: string, used = new Set<string>()): string[] {
  const wrong: string[] = [];
  postcss.parse(css).walkDecls((d) => {
    const at = (d.parent as postcss.Rule).selector, plain = d.value.replace(/var\(--wl-[\w-]+\)/g, 'token');
    if (d.value.includes('subgrid')) wrong.push(`${at}: subgrid, which the tablet does not know`);
    if (BESIDE.test(d.prop) && /[\d.]+(px|r?em|ch|vw|%)/.test(plain)) wrong.push(`${at}: ${d.prop}: ${d.value} is no token`);
    if (!/^grid-(template|template-columns|auto-columns)$/.test(d.prop)) return;
    const columns = d.prop === 'grid-template' ? d.value.split('/').at(-1)!.trim() : d.value;
    if (!/\b(auto|max-content|min-content)\b/.test(columns.replace(/repeat\(auto-fi(t|ll)/g, 'repeat(')) || atTheEnd(columns)) return;
    // One column that is as wide as what it holds has nothing beside it.
    if (/^(auto|minmax\(0, max-content\))$/.test(columns)) return;
    if (COLUMNS[at]) used.add(at); else wrong.push(`${at}: the columns ${columns} are as wide as what is in them, so what stands under them is on no line`);
  });
  return wrong;
}

test('S2 risk 8: a page of Line has no distance of its own beside a line, and no column that follows its words without a reason', () => {
  const used = new Set<string>(), files = readdirSync(join(line, 'pages')).filter((f) => f.endsWith('.css'));
  assert.ok(files.length > 10);
  assert.deepEqual(files.flatMap((f) => offences(readFileSync(join(line, 'pages', f), 'utf8'), used).map((w) => `${f}: ${w}`)), []);
  assert.deepEqual(Object.keys(COLUMNS).filter((c) => !used.has(c)), [], 'an exception nobody uses');
  // Planted, one of each kind.
  for (const bad of ['margin-left: 13px', 'padding: 0 1.5em', 'left: calc(var(--wl-space-2) + 3px)', 'gap: 4px 9px', 'grid-template-columns: auto auto', 'grid-template: auto / max-content minmax(0, 1fr)', 'grid-template-columns: subgrid']) assert.ok(offences(`.wl-page-x__y { ${bad}; }`).length, bad);
  for (const good of ['margin-left: calc(var(--wl-space-2) * -1)', 'padding: 0 var(--wl-space-page)', 'grid-template-columns: minmax(0, 1fr) auto', 'margin: 0 auto']) assert.deepEqual(offences(`.wl-page-x__y { ${good}; }`), [], good);
});

/** Every mark in a component: a fixed word, or a choice between fixed words and none. */
const strange = (code: string) => [...code.matchAll(/data-align=("[^"]*"|\{[^{}]*\})/g)].filter(([, m]) => !/^"(left|right|label|lead|note)"$/.test(m) && !/^\{align\}$/.test(m) && !/^\{[^?]*\? (undefined|'(left|right)') : (undefined|'(left|right)')\}$/.test(m)).map(([m]) => m);

test('S2 risk 6: a mark says one of five places and never a value of the flight', () => {
  const parts = ['ui', 'pages'].flatMap((folder) => (readdirSync(join(src, folder), { recursive: true }) as string[]).filter((f) => f.endsWith('.tsx')).map((f) => join(src, folder, f))), marked = parts.filter((f) => readFileSync(f, 'utf8').includes('data-align='));
  assert.ok(marked.length > 8);
  for (const f of marked) { const code = readFileSync(f, 'utf8'); assert.deepEqual(strange(code), [], f); assert.equal(code.match(/data-align/g)!.length, [...code.matchAll(/data-align=("[^"]*"|\{[^{}]*\})/g)].length, `${f}: a mark is read otherwise`); }
  // The one mark that is handed on has its two words in its type.
  assert.match(readFileSync(join(src, 'ui/line/LineNode.tsx'), 'utf8'), /align\?: 'left' \| 'right'/);
  for (const bad of ['data-align="end"', 'data-align={flight.callsign}', 'data-align={on ? name : undefined}']) assert.equal(strange(`<p ${bad}>`).length, 1, bad);
});
