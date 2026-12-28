// Every row of the maps is drawn, and what is drawn has a row. The parts in drawn/ draw the pages, each held to its list;
// here the lists are put together. A page names its scenes in a file of testing/covered/, and one part draws it.
import assert from 'node:assert/strict';
import { readdirSync } from 'node:fs';
import { test } from 'node:test';
import { activityWrong, coverageWrong, lostOf, rowsWrong, waiting, type Kept, type Maps, type Scene } from '../testing/coverage.ts';
import { drawnOf, insightIds, keptLists, together } from '../testing/drawn.ts';
import { answers, file, sentByAll, withoutComments, type Answer } from '../testing/wire.ts';
import { activities, type ActivityRow } from './activities.ts';
import { may } from './place.ts';
import { presses, rowOf, type PressId } from './presses/index.ts';
import type { ActivityId } from './rows.ts';
import { readers } from './select.ts';
import { values } from './values/index.ts';

const maps: Maps = { values, presses, activities };
const lists = keptLists(), all = together(lists);

test('risk 2: each part has its list and each list its part, and every file of covered/ is drawn by exactly one', () => {
  const here = (folder: string, ending: RegExp) => readdirSync(new URL(folder, import.meta.url)).filter((f) => ending.test(f)).map((f) => f.replace(ending, '')).sort();
  const names = here('./drawn/', /\.test\.ts$/);
  assert.deepEqual(names, Object.keys(lists).sort());
  const drawn = names.flatMap((name) => {
    const [, own, files] = /^await part\('(\w+)', \[([^\]]*)\]\);$/m.exec(withoutComments(file(`src/web/src/wire/drawn/${name}.test.ts`))) ?? [];
    assert.equal(own, name);
    return [...files.matchAll(/'([^']+)'/g)].map((m) => m[1]);
  });
  assert.deepEqual(drawn.sort(), here('../testing/covered/', /\.ts$/));
});

test('risk 1: every row is drawn, and none waits for a task or for the core', () => {
  assert.ok(all.scenes.device >= 2, 'the page of a flight is drawn');
  assert.ok(all.scenes.book > 300, `${all.scenes.book} scenes with tabs`);
  assert.deepEqual(rowsWrong(maps, all), []);
  assert.deepEqual(waiting(maps), {});
  const marked = Object.values(maps).flatMap((rows) => Object.entries(rows as Record<string, object>)).filter(([, r]) => 'until' in r || 'newInCore' in r).map(([id]) => id);
  assert.deepEqual(marked, []);
  assert.ok(Object.keys(values).length > 200 && Object.keys(presses).length > 130 && Object.keys(activities).length === 22);
});

test('nothing of the insights of 1.0.14 is lost: each value and press stands on its tab, by its own id or by that of its new place, but for the one listed as gone', () => {
  const kept = JSON.parse(file('tests/fixtures/pin/insights-1.0.14.json')) as Kept[];
  assert.equal(new Set(kept.map((k) => k.was)).size, 113);
  assert.deepEqual(kept.filter((k) => k.gone).map((k) => k.was), ['ins.pass.all']);
  assert.deepEqual(insightIds(), new Set(kept.flatMap((k) => [k.was, ...(k.now ?? [])])));
  assert.deepEqual(lostOf(kept, all.tabs), []);
  const drawn = (tab: string, id: string) => drawnOf([{ name: 'sample', place: 'pc', markup: `<button role="tab" aria-selected="true">${tab}</button><b data-v="${id}"></b>` }], new Set(['a.one', 'b.one'])).tabs;
  const one: Kept = { was: 'a.one', what: 'One', on: ['You'] };
  assert.deepEqual(lostOf([one], drawn('You', 'a.one')), []);
  assert.deepEqual(lostOf([one], drawn('Flights', 'a.one')), ['a.one (One): a.one is not drawn', 'a.one (One): not on You']);
  assert.deepEqual(lostOf([{ ...one, now: ['b.one'] }], drawn('You', 'b.one')), []);
});

test('a row without a drawing, a drawing without a row, and a mark that is over fail', () => {
  const row = { shows: 'x', reads: [], shape: ['text'], missing: 'hide', pace: 'snap' } as const;
  const few = (more: object = {}): Maps => ({ values: { 'a.one': { ...row, ...more } }, presses: { 'a.press': { on: 'x', does: 'x', who: 'pc' } }, activities: {} });
  const drawn = (markup: string, place: 'pc' | 'device' = 'pc'): Scene[] => [{ name: 'sample', place, markup }];
  const whole = '<b data-v="a.one">1</b><button data-press="a.press">x</button>';
  assert.deepEqual(coverageWrong(few(), drawn(whole)), []);
  assert.match(coverageWrong(few(), drawn('<button data-press="a.press">x</button>')).join(), /^a\.one: no scene draws it/);
  assert.deepEqual(coverageWrong(few({ until: 'E1' }), drawn('<button data-press="a.press">x</button>')), []);
  assert.match(coverageWrong(few({ until: 'E1' }), drawn(whole)).join(), /^a\.one: it is drawn: take until: 'E1' off$/);
  assert.match(coverageWrong(few(), drawn(`${whole}<i data-v="a.two"></i>`)).join(), /^a\.two: drawn as data-v/);
  assert.match(coverageWrong(few(), drawn(whole, 'device')).join(), /^a\.press: for the PC only, and drawn on a device/);
});

test('risk 7: an action wayPoint works on without its activity fails', () => {
  assert.deepEqual(activityWrong(maps), []);
  const sample = { on: 'Button', does: 'something new', who: 'all', works: 'act.new' as ActivityId } as const;
  assert.deepEqual(activityWrong({ ...maps, presses: { ...presses, 'a.new': sample } }), ['a.new: wayPoint works on it, and act.new is no row of the activities']);
});

/**
 * States of a step that no pinned answer has. The core sends them all the same: contract.test.ts holds each to its enum. A state that is
 * pinned comes off the list; a new step without a pinned state fails.
 */
const unseen: Partial<Record<ActivityId, string[]>> = {
  'act.jumpseat': ['working', 'reading'],
  'act.read': ['checking'],
  'act.leave': ['leaving'],
  'act.back': ['checking', 'connecting', 'lookingForPlan', 'filing'],
  'act.closing': ['closing'],
  'act.sessions': ['checking'],
  'act.switch': ['working'],
  'act.update': ['installing'],
  'act.history': ['reading'],
};
const texts = (v: unknown): string[] => (typeof v === 'string' ? [v] : v && typeof v === 'object' ? Object.values(v).flatMap(texts) : []);
function notSeen(r: ActivityRow): string[] {
  const all = answers(), said = new Set(r.reads.flatMap((id) => {
    const [answer, name] = id.split('.') as [Answer, string];
    const read = (readers[answer] as Record<string, (body: never) => unknown>)[name];
    return all[answer].flatMap(([, body]) => texts(read(body as never)));
  }));
  return r.steps.flatMap((s) => s.at).filter((at) => !said.has(at));
}

test('a step names a state that a pinned answer has, or that is still to come, or that is on the list', () => {
  for (const [id, r] of Object.entries(activities) as [ActivityId, ActivityRow][]) {
    if (r.newInCore) assert.equal(unseen[id], undefined, id);
    else assert.deepEqual(notSeen(r), unseen[id] ?? [], id);
  }
  assert.deepEqual(notSeen({ ...activities['act.start'], steps: [{ name: 'New', at: ['neverHeard'] }] }), ['neverHeard']);
});

test('a control that sets a value names its kind, and it is the kind its words say', () => {
  const said = { Switch: 'switch', Choice: 'choice', Box: 'box', Slider: 'slider', Field: 'field' } as const;
  for (const id of Object.keys(presses) as PressId[]) {
    const { on, kind } = rowOf(id), word = /^(Switch|Choice|Box|Slider|Field)(es|s)?\b/.exec(on)?.[1] as keyof typeof said | undefined;
    if (word) assert.equal(kind, said[word], `${id}: ${on}`);
  }
});

test('risk 13: the presses of the maps, to be put beside those of another day', async (t) => {
  const sent = await sentByAll(), ids = Object.keys(presses) as PressId[];
  const lines = ids.map((id) => {
    const r = rowOf(id);
    return [id, r.who, may(id, 'device') ? 'device too' : 'PC', r.opens ?? 'no window', r.kind ?? 'press', ...new Set(sent.filter((s) => s.id === id).map((s) => `${s.method} ${s.url}`))].join(' | ');
  });
  assert.equal(new Set(ids).size, lines.length);
  // All of them with WIRE_ROWS=1; otherwise how many go where.
  if (process.env.WIRE_ROWS) lines.forEach((l) => t.diagnostic(l));
  t.diagnostic(`${ids.length} presses, ${new Set(sent.map((s) => s.id)).size} go to the core, ${ids.filter((id) => rowOf(id).leads).length} are links, ${ids.filter((id) => rowOf(id).who === 'pc').length} are for the PC only`);
});
