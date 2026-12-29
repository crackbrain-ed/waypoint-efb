// Each fact once on a screen, over every drawn scene of a flight: no figure, time or name stands twice, and no text has a word that another
// one stands for. The scenes hold what the page draws, so nothing is opened here.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';

interface Said { words: string; second?: string }
interface View {
  lead?: Value; values: Value[]; sentence?: Said | null; questions?: { sentence: Said }[]; header: { meta?: string };
  steps?: { wide: { steps: { name: string; said?: string; words?: string }[] } | null }; line: { nodes: { label: string; note: string | null; time: string | null }[] };
}
interface Value { label?: string; figure?: string | null; unit?: string; under?: string; sign?: string }

/** The phrases that another one stands for, whole. */
const NEVER = [/can't see ATC/i, /no ATC seen online/i, /nobody is online/i, /can't be read/i, /\bunavailable\b/i, /\bno data\b/i, /\bapprox\b/i, /\best\.\s/i, /nothing to press/i, /\bcountdown\b/i, /\bpress in\b/i];
/** A report that is read as a whole keeps its values, and a sentence may name one of the rows: neither is looked at here. */
const folder = new URL('../../../../design-system/line/scenes/', import.meta.url);
const scenes = readdirSync(folder).filter((f) => f.endsWith('.json')).map((f) => [f.slice(0, -5), JSON.parse(readFileSync(new URL(f, folder), 'utf8')) as Record<string, View>] as const);
const drawn = scenes.map(([scene, all]) => [scene, Object.entries(all).filter(([, v]) => v?.values && v.line?.nodes && v.header)] as const).filter(([, all]) => all.length > 0);

const texts = (all: (string | null | undefined)[]): string[] => all.filter((t): t is string => !!t);
function faultsOf(v: View): string[] {
  const top = [...(v.lead ? [v.lead] : []), ...v.values], said = [...(v.sentence ? [v.sentence] : []), ...(v.questions ?? []).map((q) => q.sentence)], rows = v.steps?.wide?.steps ?? [], { nodes } = v.line;
  const values = top.map((x) => texts([x.figure, x.unit, x.under, x.sign]).join(' ')), sentences = [...new Set(said.map((x) => texts([x.words, x.second]).join(' ')))], notes = nodes.flatMap((n) => texts([n.note, n.time])), head = texts([v.header.meta]);
  const places = [...values, ...sentences, ...notes, ...head], times = places.flatMap((t) => [...new Set(t.match(/\b\d\d:\d\d/g))]);
  const has = (text: string, name: string) => ` ${text.replace(/[.,:]/g, ' ')} `.includes(` ${name} `);
  // A single figure is often another fact with the same number.
  const names = [...top.flatMap((x) => (x.figure && /^[A-Z\d][A-Z\d.,]+$/.test(x.figure) ? [x.figure] : [])), ...rows.map((x) => x.name)];
  return [
    ...[...new Set(times)].filter((t) => times.filter((x) => x === t).length > 1).map((t) => `${t} stands twice`),
    ...[...new Set(names)].filter((n) => [...notes, ...head, ...(rows.some((x) => x.name === n) ? values : sentences)].some((t) => has(t, n))).map((n) => `${n} stands twice`),
    ...[...places, ...nodes.map((n) => n.label), ...rows.flatMap((x) => texts([x.name, x.said, x.words]))].flatMap((t) => NEVER.filter((x) => x.test(t)).map((x) => `"${t}" has ${x.source}`)),
  ];
}

/** How many faults a scene still has. A number here only goes down; a scene that is not named has none. */
const OPEN: Record<string, number> = { atc: 6, away: 24, carried: 3, cruise: 3, dispatch: 18, foot: 7, light: 7, missing: 7, stages: 15, starting: 2 };

test('no figure, time or name stands twice on a drawn screen, and no text has a word another one stands for', () => {
  assert.ok(drawn.length > 10);
  const found = drawn.map(([scene, all]) => [scene, all.flatMap(([view, v]) => faultsOf(v).map((f) => `${view}: ${f}`))] as const).filter(([, all]) => all.length > 0);
  for (const [scene, all] of found) assert.ok(all.length <= (OPEN[scene] ?? 0), `${scene} has ${all.length}:\n${all.join('\n')}`);
  assert.deepEqual(Object.fromEntries(found.map(([scene, all]) => [scene, all.length])), OPEN, 'fewer than are listed: lower the number');
});

test('it finds a time, a figure and a name that stand twice, and a word another one stands for', () => {
  const view = (more: Partial<View>): View => ({ values: [{ figure: '10:03', unit: 'Z' }, { figure: 'XTWN' }], header: { meta: 'Example Air' }, line: { nodes: [{ label: 'Off blocks', note: null, time: null }] }, steps: { wide: { steps: [{ name: 'vPilot' }] } }, ...more });
  const node = (note: string | null, time: string | null = null) => ({ line: { nodes: [{ label: 'Stop', note, time }] } });
  assert.deepEqual(faultsOf(view({ sentence: { words: 'vPilot is starting.' } })), []);
  assert.deepEqual(faultsOf(view(node(null, '10:03Z'))), ['10:03 stands twice']);
  assert.deepEqual(faultsOf(view({ header: { meta: 'Example Air, XTWN' } })), ['XTWN stands twice']);
  assert.deepEqual(faultsOf(view(node('vPilot'))), ['vPilot stands twice']);
  assert.equal(faultsOf(view({ sentence: { words: 'wayPoint files it. Nothing to press.' } })).length, 1);
});
