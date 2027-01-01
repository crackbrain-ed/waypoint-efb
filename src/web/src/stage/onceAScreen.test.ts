// Each fact once on a screen, over every drawn scene of a flight: no figure, time, name or phrase stands twice, and no text has a word that
// another one stands for. The scenes hold what the page draws, so nothing is opened here.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { keptFaults, neverIn, sentencesOf } from '../testing/banned.ts';
import { besideRows } from '../ui/line/geometry.ts';

interface Said { words: string; second?: string }
interface View {
  lead?: Value; values: Value[]; sentence?: Said | null; questions?: { sentence: Said }[]; header: { meta?: string };
  steps?: { wide: { steps: { name: string; said?: string; words?: string }[] } | null }; line: { nodes: { label: string; note: string | null; time: string | null }[] };
}
interface Value { label?: string; figure?: string | null; unit?: string; under?: { text: string }; sign?: string }

/** A report that is read as a whole keeps its values, and a sentence may name one of the rows: neither is looked at here. */
const folder = new URL('../../../../design-system/line/scenes/', import.meta.url);
const scenes = readdirSync(folder).filter((f) => f.endsWith('.json')).map((f) => [f.slice(0, -5), JSON.parse(readFileSync(new URL(f, folder), 'utf8')) as Record<string, View>] as const);
const drawn = scenes.map(([scene, all]) => [scene, Object.entries(all).filter(([, v]) => v?.values && v.line?.nodes && v.header)] as const).filter(([, all]) => all.length > 0);

const texts = (all: (string | null | undefined)[]): string[] => all.filter((t): t is string => !!t);
/** Three words in a row that stand twice in the sentence and its second line, or there and in a row. A sentence may have the whole name of a row. */
function phrasesTwice(sentences: string[], rows: { name: string; said?: string; words?: string }[]): string[] {
  const names = rows.map((x) => x.name.toLowerCase()).sort((a, b) => b.length - a.length);
  const threes = (text: string) => { const words = text.toLowerCase().match(/[\p{L}\d]+(?:['’.,:][\p{L}\d]+)*|\n/gu) ?? []; return words.slice(2).map((_, i) => words.slice(i, i + 3).join(' ')).filter((three) => !three.includes('\n')); };
  const said = [...new Set(sentences)].flatMap((text) => [...new Set(threes(names.reduce((t, name) => t.replaceAll(name, '\n'), text.toLowerCase())))]);
  const below = new Set(rows.flatMap((x) => texts([x.name, x.said, x.words]).flatMap(threes)));
  return [...new Set(said.filter((three, i) => said.indexOf(three) < i || below.has(three)))];
}
/** The runway in use stands on top, and the one read ahead of the aircraft under Take-off: two facts, also where they are the same runway. */
const readAhead = (n: { label: string; note: string | null }) => n.label === 'Take-off' && /^Runway \w+$/.test(n.note ?? '');
function faultsOf(v: View): string[] {
  const top = [...(v.lead ? [v.lead] : []), ...v.values], said = [...(v.sentence ? [v.sentence] : []), ...(v.questions ?? []).map((q) => q.sentence)], rows = v.steps?.wide?.steps ?? [], nodes = besideRows(v.line.nodes, rows);
  const values = top.map((x) => texts([x.figure, x.unit, x.under?.text, x.sign]).join(' ')), sentences = [...new Set(said.map((x) => texts([x.words, x.second]).join(' ')))], notes = nodes.flatMap((n) => texts([readAhead(n) ? null : n.note, n.time])), head = texts([v.header.meta]);
  const places = [...values, ...sentences, ...notes, ...head], times = places.flatMap((t) => [...new Set(t.match(/\b\d\d:\d\d/g))]);
  // The hour of a time is no figure of its own.
  const has = (text: string, name: string) => ` ${text.replace(/[.,:](?!\d)/g, ' ')} `.includes(` ${name} `);
  const free = (text: string) => ALLOWED.reduce((t, one) => t.replace(one, ' '), text);
  // A single figure is often another fact with the same number.
  const names = [...top.flatMap((x) => (x.figure && /^[A-Z\d][A-Z\d.,]+$/.test(x.figure) ? [x.figure] : [])), ...rows.map((x) => x.name)];
  const twice = rows.map((x) => x.name).filter((n, i, all) => all.indexOf(n) < i);
  return [
    ...twice.map((n) => `${n} has two rows`),
    ...[...new Set(times)].filter((t) => times.filter((x) => x === t).length > 1).map((t) => `${t} stands twice`),
    ...[...new Set(names)].filter((n) => [...notes, ...head, ...(rows.some((x) => x.name === n) ? values : sentences.map(free))].some((t) => has(t, n))).map((n) => `${n} stands twice`),
    ...[...places, ...nodes.map((n) => n.label), ...rows.flatMap((x) => texts([x.name, x.said, x.words]))].flatMap(sentencesOf).flatMap((one) => neverIn(one).map((phrase) => `"${phrase}": ${one}`)),
    ...phrasesTwice(said.flatMap((x) => texts([x.words, x.second])), rows).map((p) => `"${p}" stands twice`),
  ];
}

/** Who asks, a button by its name, what to load or set, and a controller's own words: said again where the pilot acts. */
const ALLOWED = [/\b\w+ asks for a security check\./g, /\bSend to \w+/g, /\bLoad the \w+/g, /\b[Ss]et network \w+/g, /\bcontact me on [\d.]+/g];

test('no figure, time, name or phrase stands twice on a drawn screen, and no text has a word another one stands for', () => {
  assert.ok(drawn.length > 10);
  assert.deepEqual(keptFaults(drawn.flatMap(([scene, all]) => all.flatMap(([view, v]) => faultsOf(v).map((f): [string, string] => [`scene.${scene}`, `${view}: ${f}`]))), (part) => part.startsWith('scene.')), []);
});

test('it finds a time, a figure, a name and a phrase that stand twice, and a word another one stands for', () => {
  const view = (more: Partial<View>): View => ({ values: [{ figure: '10:03', unit: 'Z' }, { figure: 'XTWN' }], header: { meta: 'Example Air' }, line: { nodes: [{ label: 'Off blocks', note: null, time: null }] }, steps: { wide: { steps: [{ name: 'vPilot' }] } }, ...more });
  const node = (note: string | null, time: string | null = null) => ({ line: { nodes: [{ label: 'Stop', note, time }] } });
  assert.deepEqual(faultsOf(view({ sentence: { words: 'vPilot is starting.' } })), []);
  assert.deepEqual(faultsOf(view(node(null, '10:03Z'))), ['10:03 stands twice']);
  assert.deepEqual(faultsOf(view({ header: { meta: 'Example Air, XTWN' } })), ['XTWN stands twice']);
  assert.deepEqual(faultsOf(view(node('vPilot'))), [], 'the row has it, and the stop leaves it out');
  const runway = (label: string) => faultsOf(view({ values: [{ figure: '16' }], line: { nodes: [{ label, note: 'Runway 16', time: null }] } }));
  assert.deepEqual([runway('Take-off'), runway('Landing')], [[], ['16 stands twice']]);
  assert.deepEqual(faultsOf(view({ steps: { wide: { steps: [{ name: 'vPilot' }, { name: 'vPilot' }] } } })), ['vPilot has two rows']);
  assert.equal(faultsOf(view({ sentence: { words: 'wayPoint files it. Nothing to press.' } })).length, 1);
  const steps = (sentence: Said, ...all: { name: string; said?: string }[]) => faultsOf(view({ sentence, steps: { wide: { steps: all } } }));
  assert.deepEqual(steps({ words: 'You are not signed in to vAMSYS.', second: 'Press Sign in to vAMSYS.' }), ['"in to vamsys" stands twice']);
  assert.deepEqual(steps({ words: 'Then wayPoint reads your plan.' }, { name: 'SimBrief', said: 'wayPoint reads your plan' }), ['"waypoint reads your" stands twice', '"reads your plan" stands twice']);
  assert.deepEqual(steps({ words: 'Example App 4 is starting.' }, { name: 'Example App 4', said: 'starts with the sim' }, { name: 'vPilot', said: 'starts with the sim' }), [], 'the name of a row, and one state on two rows');
  const on = (words: string) => faultsOf(view({ values: [{ figure: 'VATSIM' }, { figure: 'XTWN' }, { figure: '120' }], sentence: { words } }));
  assert.deepEqual(on('VATSIM asks for a security check. Press Send to VATSIM. Load the XTWN at XEXA. Tower is on 120.500.'), []);
  assert.deepEqual(on('Sent to VATSIM. Your XTWN is on 120.'), ['VATSIM stands twice', 'XTWN stands twice', '120 stands twice']);
});
