// Every row of the maps is drawn, and what is drawn has a row. The pages are drawn here from the pinned answers;
// each page adds its own.
import assert from 'node:assert/strict';
import { readdirSync } from 'node:fs';
import { after, test } from 'node:test';
import { activityWrong, coverageWrong, waiting, type Maps, type Scene } from '../testing/coverage.ts';
import { airportViews } from '../testing/airportViews.ts';
import { stageViews } from '../testing/stageViews.ts';
import { close, document, media } from '../testing/dom.ts';
import { openLine, openWaiting } from '../testing/line.ts';
import { allOpen, openSettings, tick } from '../testing/settings.ts';
import { settingsViews } from '../testing/settingsViews.ts';
import { load } from '../testing/snapshots.ts';
import type { Snapshot } from '../state.ts';
import { answers, file, sentByAll, type Answer } from '../testing/wire.ts';
import { activities, type ActivityRow } from './activities.ts';
import { may } from './place.ts';
import { presses, rowOf, type PressId } from './presses/index.ts';
import type { ActivityId } from './rows.ts';
import { readers } from './select.ts';
import { values } from './values/index.ts';

const maps: Maps = { values, presses, activities };
after(close);
function noReport(s: Snapshot): Snapshot { s.flight!.weather = null; return s; }
/** The pages, each from the pinned answers that show it. */
const scenes: Scene[] = [];
const flights: [string, unknown][] = [
  ...answers().live.filter(([n]) => /(cruise|vatsim-(taxi-out|climb|descent|approach|taxi-in))\.json$/.test(n)), ['a cruise off its route', stageViews.cruise.offroute()[0]],
  ['at the stand', stageViews.stages.stand()[0]], ['at the stand without a report', noReport(stageViews.stages.stand()[0])], ['a landing with its G', stageViews.stages.taxiIn()[0]], ['a wrong altimeter', stageViews.stages.altimeter()[0]],
  ...Object.entries(airportViews).map(([name, make]): [string, unknown] => [`the light or the weather: ${name}`, make()]),
  ...Object.entries(stageViews.foot).map(([name, view]): [string, unknown] => [`the foot: ${name}`, view()[0]]),
  ...Object.entries(stageViews.atc).map(([name, view]): [string, unknown] => [`ATC: ${name}`, view()[0]]),
];
for (const [name, answer] of flights) for (const place of ['pc', 'device'] as const) {
  const { page, end } = await openLine(answer as Snapshot, { lock: { here: place } });
  if (page.all('.wl-app-shell').length) scenes.push({ name: `${name} on ${place}`, place, markup: page.app.outerHTML });
  // Each list one press away, beside its value and on a phone.
  for (const phone of [false, true]) {
    media.phone = phone;
    for (const wire of page.all('[data-press="more.value"]').map((e) => e.dataset.v)) {
      page.click(page.find(`[data-press="more.value"][data-v="${wire}"]`));
      scenes.push({ name: `${name} on ${place}, the list of ${wire}`, place, markup: document.querySelector(phone ? '.wl-bottom-sheet' : '.wl-popover')!.outerHTML });
      page.click(document.querySelector<HTMLElement>('.wl-scrim')!);
    }
  }
  // And of each stop of the line.
  media.phone = false;
  page.all('[data-press="more.stop"]').forEach((_, i) => {
    page.click(page.all('[data-press="more.stop"]')[i]);
    scenes.push({ name: `${name} on ${place}, a stop`, place, markup: document.querySelector('.wl-popover')!.outerHTML });
    page.click(document.querySelector<HTMLElement>('.wl-scrim')!);
  });
  // The list behind an airport's name, and the report as it was sent.
  page.click(page.find('[data-press="wx.more"]'));
  scenes.push({ name: `${name} on ${place}, the list of an airport`, place, markup: document.querySelector('.wl-popover')!.outerHTML });
  page.click(document.querySelector<HTMLElement>('.wl-scrim')!);
  if (page.all('[data-press="wx.side"][value="metar"]').length) {
    page.click(page.find('[data-press="wx.side"][value="metar"]'));
    scenes.push({ name: `${name} on ${place}, as it was sent`, place, markup: page.app.outerHTML });
    page.click(page.find('[data-press="wx.side"][value="brief"]'));
  }
  for (const opens of page.all('[data-press="net.menu"]').slice(0, 1)) {
    page.click(opens);
    scenes.push({ name: `${name} on ${place}, the menu of the online state`, place, markup: document.querySelector('.wl-popover')!.outerHTML });
    page.click(document.querySelector<HTMLElement>('.wl-scrim')!);
  }
  if (place === 'pc' && page.all('[data-press="away.leave"]').length) {
    page.click(page.button('Step away'));
    scenes.push({ name: `${name}, a press on its way`, place, markup: page.app.outerHTML });
  }
  end();
}
// The places and the sim, while a page is on its way.
for (const place of ['pc', 'device'] as const) {
  const { page, end } = await openWaiting(load('vatsim-cruise'), 'flight', { lock: { here: place } });
  scenes.push({ name: `a page on its way on ${place}`, place, markup: page.find('.wl-page-around__nav').outerHTML });
  end();
}
// What lies over the page: the data of its gallery scenes, which their tests hold to the page (pages/around/Dialogs.test.ts, aroundTablet.test.ts).
for (const [name, place] of [['around', 'pc'], ['around-tablet', 'device']] as const) {
  for (const [view, shown] of Object.entries(JSON.parse(file(`design-system/line/scenes/${name}.json`)) as object)) {
    scenes.push({ name: `${name}, ${view}`, place, markup: JSON.stringify(shown).replace(/"(data-(?:v|press|act))":/g, '$1=').replace(/"press":/g, 'data-press=') });
  }
}
// A page with parts of its own names its scenes in a file of its own, src/testing/covered/<name>.ts.
for (const file of readdirSync(new URL('../testing/covered/', import.meta.url)).sort()) scenes.push(...await ((await import(`../testing/covered/${file}`)) as { default: () => Promise<Scene[]> }).default());
// Settings with every row open, its two questions, and the settings that could not be read.
for (const place of ['pc', 'device'] as const) {
  const { snapshot, view, catalogue } = settingsViews[place === 'pc' ? 'accounts' : 'device']();
  snapshot.lists = { version: 'v1', at: 'read', airline: { name: 'Example Air', list: [{ id: '1', name: 'Example Air', prefix: 'XEA', current: true }, { id: '2', name: 'Example Wings', prefix: 'XWN', current: false }], switch: { at: 'chooseInWindow' } } } as unknown as Snapshot['lists'];
  const real = catalogue.plugins.find((p) => p.id === 'real')!;
  if (place === 'pc') Object.assign(real.settings![0], { value: 'set', ending: '1234', remove: { route: '/api/setup/fr24/remove' } });
  view.realWorld = { hasKey: true, last4: '1234', ceiling: 2000 } as typeof view.realWorld;
  const { page, sent, press, type, end } = await openSettings({ snapshot, holds: { view, catalogue, reads: [] }, lock: { here: place } });
  await allOpen(page);
  const add = (name: string) => scenes.push({ name: `Settings on ${place}, ${name}`, place, markup: document.body.innerHTML });
  add('all open');
  if (place === 'pc') {
    await press('account-real-key-saved', 'acct.key.remove');
    add('a key to be taken away');
    page.click([...document.querySelectorAll<HTMLElement>('.wl-dialog button')].at(0)!);
  }
  type('account-live-id', '9000002');
  // The question of what was used is on its way, and the change waits for it.
  while (sent.length && sent.at(-1)!.url.endsWith('/usage')) await sent.pop()!.answer(view);
  await press('account-live-id', 'acct.save');
  await sent.at(-1)!.answer({ error: { code: 'history-question', message: 'Choose what happens to it.' } }, 409);
  await tick();
  add('the question of the history');
  page.click([...document.querySelectorAll<HTMLElement>('.wl-dialog button')].at(0)!);
  end();
}
const unread = await openSettings({ holds: { ...settingsViews.accounts(), reads: [], fails: { setup: Response.json({ error: { code: 'x', message: 'The file is locked.' } }, { status: 500 }) } } });
scenes.push({ name: 'Settings that could not be read', place: 'pc', markup: unread.page.app.outerHTML });
unread.end();
test('risk 1: every row is drawn, and none waits for a task or for the core', () => {
  assert.ok(scenes.filter((s) => s.place === 'device').length >= 2, 'the page of a flight is drawn');
  assert.deepEqual(coverageWrong(maps, scenes), []);
  assert.deepEqual(waiting(maps), {});
  const marked = Object.values(maps).flatMap((rows) => Object.entries(rows as Record<string, object>)).filter(([, r]) => 'until' in r || 'newInCore' in r).map(([id]) => id);
  assert.deepEqual(marked, []);
  assert.ok(Object.keys(values).length > 200 && Object.keys(presses).length > 130 && Object.keys(activities).length === 22);
});

/** What a pilot of 1.0.14 had in the Logbook: each value and press with the tabs it stands on now, and the ids of today where it has others. A dialog has no tab. */
interface Kept { was: string; what: string; on: string[] | null; now?: string[]; /** Why it is not there any more. */ gone?: string }
const tabOf = (markup: string) => /role="tab"[^>]*aria-selected="true"[^>]*>(?:<[^>]*>)*([^<]*)/.exec(markup)?.[1] ?? null;
const lostOf = (kept: Kept[], drawn: Scene[]): string[] => {
  const places = drawn.map(({ markup }) => ({ tab: tabOf(markup), ids: new Set([...markup.matchAll(/\bdata-(?:v|press)="([^"]*)"/g)].map((m) => m[1])) }));
  return kept.flatMap(({ was, what, on, now = [was], gone }) => {
    if (gone) return places.some((p) => p.ids.has(was)) ? [`${was} (${what}): is drawn, and listed as gone`] : [];
    const there = (id: string, tab?: string) => places.some((p) => p.ids.has(id) && (!on || (tab ? p.tab === tab : on.includes(p.tab ?? ''))));
    return [...now.filter((id) => !there(id)).map((id) => `${was} (${what}): ${id} is not drawn`), ...(on ?? []).filter((tab) => !now.some((id) => there(id, tab))).map((tab) => `${was} (${what}): not on ${tab}`)];
  });
};

test('nothing of the insights of 1.0.14 is lost: each value and press stands on its tab, by its own id or by that of its new place, but for the one listed as gone', () => {
  const kept = JSON.parse(file('tests/fixtures/pin/insights-1.0.14.json')) as Kept[];
  assert.equal(new Set(kept.map((k) => k.was)).size, 113);
  assert.deepEqual(kept.filter((k) => k.gone).map((k) => k.was), ['ins.pass.all']);
  assert.deepEqual(lostOf(kept, scenes), []);
  const drawn = (tab: string, id: string): Scene[] => [{ name: 'sample', place: 'pc', markup: `<button role="tab" aria-selected="true">${tab}</button><b data-v="${id}"></b>` }];
  const one: Kept = { was: 'a.one', what: 'One', on: ['You'] };
  assert.deepEqual(lostOf([one], drawn('You', 'a.one')), []);
  assert.deepEqual(lostOf([one], drawn('Flights', 'a.one')), ['a.one (One): a.one is not drawn', 'a.one (One): not on You']);
  assert.deepEqual(lostOf([{ ...one, now: ['b.one'] }], drawn('You', 'b.one')), []);
});

// ---- One thing stands first (R1)

const SIZES = ['title', 'call', 'ask', 'word', 'figure'], styles = readdirSync(new URL('../../../../design-system/line/', import.meta.url), { recursive: true, encoding: 'utf8' }).map((f) => f.replaceAll('\\', '/'))
  .filter((f) => /^(components|pages)\//.test(f) && f.endsWith('.css')).map((f) => file(`design-system/line/${f}`)).join('\n').replace(/\/\*[^]*?\*\//g, '');
const large = [...styles.matchAll(/([^{};]+)\{[^{}]*?\bfont: var\(--wl-type-(title|call|ask|word|figure)\)/g)].map((m) => ({ of: m[1].trim(), size: SIZES.indexOf(m[2]) })).filter((r) => !r.of.includes('::'));
/** What is written largest in the open part of a page, and it is no score. */
const firstWrong = ({ name, markup }: Scene): string[] => {
  const page = document.createElement('div');
  page.innerHTML = markup;
  const sizes = new Map<Element, number>();
  for (const { of, size } of large) for (const e of page.querySelectorAll(`[role="tabpanel"] :is(${of})`)) sizes.set(e, Math.max(size, sizes.get(e) ?? 0));
  const top = [...sizes].filter(([, size]) => size === Math.max(...sizes.values())).map(([e]) => e);
  return [...(top.length > 1 ? [`${name}: as large as each other: ${top.map((e) => e.textContent).join(' | ')}`] : []), ...top.filter((e) => /score/i.test(`${e.textContent} ${e.className}`)).map((e) => `${name}: a score stands first: ${e.textContent}`)];
};

test('risk 3: on every page of the Logbook one thing stands first, and never a score', () => {
  const book = scenes.filter((s) => tabOf(s.markup) !== null);
  assert.ok(large.length > 12 && book.length > 300, `${large.length} sizes, ${book.length} scenes`);
  assert.deepEqual(book.flatMap(firstWrong), []);
  const planted = (inside: string): Scene => ({ name: 'sample', place: 'pc', markup: `<div role="tabpanel"><h2 class="wl-page-insights__answer">8 landings</h2>${inside}</div>` });
  assert.deepEqual(firstWrong(planted('<b class="wl-value__figure">3</b>')), []);
  assert.deepEqual(firstWrong(planted('<h2 class="wl-page-insights-you__top">40 flights</h2>')), ['sample: as large as each other: 40 flights | 8 landings']);
  assert.match(firstWrong(planted('<b class="wl-lead-value__figure">Score 88</b>')).join(), /a score stands first/);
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
