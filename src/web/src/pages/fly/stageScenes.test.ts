// The gallery's scenes of the stages are the page itself: their data are the stage model's, and both draw the same.
//   UPDATE_SCENES=1 node --test src/pages/fly/stageScenes.test.ts      writes the data anew; then renew the pictures (npm run test:gallery)
import assert from 'node:assert/strict';
import { readFileSync, writeFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { activities } from '../../wire/activities.ts';
import { counting } from '../../stage/debrief/held.ts';
import { askedOf, awayOf, haltOf, notesOf, underStop, VALUES } from './steps.ts';
import type { StageSentence } from '../../stage/sentence.ts';
import { isFlying } from '../../flightScreen.ts';
import type { Snapshot } from '../../state.ts';
import type { Modes } from '../../testing/footViews.ts';
import { eventsOf, stageViews } from '../../testing/stageViews.ts';
import { act, close, createElement, createRoot, document, source } from '../../testing/dom.ts';
import { openLine, tick } from '../../testing/line.ts';

after(close);
const { stageModel } = await source('/src/stage/model.ts') as typeof import('../../stage/model.ts');
const { unknownHere } = await source('/src/pages/fly/Going.tsx') as typeof import('./Going.tsx');
const { flown } = await source('/src/stage/going.ts') as typeof import('../../stage/going.ts');
const { moreOf } = await source('/src/stage/dialogs.ts') as typeof import('../../stage/dialogs.ts');
const { signOf } = await source('/src/stage/emergency.ts') as typeof import('../../stage/emergency.ts');
const { headOf } = await source('/src/stage/head.ts') as typeof import('../../stage/head.ts');
const { flightTime } = await source('/src/stage/planFacts.ts') as typeof import('../../stage/planFacts.ts');
const { inParts } = await source('/src/stage/planPart.ts') as typeof import('../../stage/planPart.ts');
const { valueProps } = await source('/src/pages/stageParts.tsx') as typeof import('../stageParts.tsx');
const { skyAcross } = await source('/src/sky.ts') as typeof import('../../sky.ts');
const { lightOf } = await source('/src/stage/sky.ts') as typeof import('../../stage/sky.ts');
const { footOf } = await source('/src/stage/foot.ts') as typeof import('../../stage/foot.ts');
const { endsOf } = await source('/src/stage/light.ts') as typeof import('../../stage/light.ts');
const { airlineName, eventNotes, flightNow, footEvents } = await source('/src/stage/events.ts') as typeof import('../../stage/events.ts');
const { write } = await source('/src/wire/keep.ts') as typeof import('../../wire/keep.ts');
const { places } = await source('/src/pages/registry.ts') as typeof import('../registry.ts');

function dataOf(scene: string, [told, lost, modes = {}]: [Snapshot, boolean, Modes?]) {
  const s = flown(told);
  const m = stageModel(s, { lost, acts: activities });
  assert.ok(m.built);
  const { callsign, from, to, free, meta, clock } = headOf(s, m.values.some((v) => v.wire === 'dis.type')), props = m.values.map((v) => ({ lead: v.lead, p: { ...(v.lead && v.word && { word: true }), ...valueProps(v, s.now, lost), more: v.more.rows.length ? { press: 'more.value', open: false } : undefined } }));
  const said = (x: StageSentence) => ({ tone: x.tone, icon: x.icon, app: x.app, words: x.text, second: x.second, tag: x.tag, state: x.state, share: x.share, time: x.time, ends: x.ends, work: !lost });
  const parted = (list: (typeof m)['list']) => ({ ...list, rows: inParts(list.rows, m.planSource) });
  type Pressed = { press: string; label: string; name?: string; icon: string | null; disabled: boolean; busy?: boolean };
  const drawn = (kind: string, b: Pressed | null | undefined) => (b ? [{ kind, icon: b.icon ?? undefined, label: b.label, press: b.press, disabled: b.disabled }] : []);
  const { sentence, buttons, net: { state, text, short, stale }, picture, atc, calls, clear, ways } = m;
  const one = ({ press, label, name, icon, disabled, busy }: Pressed) => ({ press, label, name, icon: icon ?? undefined, disabled, busy, ...(press === VALUES.press && { opens: false }) });
  const asked = askedOf(m, () => true), notesDrawn = notesOf(asked, lost).map(({ filled, quiet, answers, outs, below }) => ({ below, ...(quiet && counting({ key: '', presses: [quiet] }) && { counts: true }), filled: filled ? one(filled) : undefined, quiet: quiet ? one(quiet) : undefined, ...(answers.length > 0 && { answers: answers.map(one) }), outs: { on: outs.on.map(one), without: outs.without.map(one), stop: outs.stop.map(one) } })), halt = haltOf(m.stop);
  const under = (room: boolean | 'small') => { const u = underStop(m.step, room, m.sentence?.text, m.sentence?.second); return u && { ...u, steps: u.steps.map(({ app, ...x }) => x), all: m.step!.steps.length > 1 }; };
  // The address itself stays out of the design system, also that of the printed plan.
  const goes = ({ text, press, href, icon, opens }: (typeof ways.menu)[number]) => ({ text, press, href: href ? '#' : undefined, icon, outside: opens ?? undefined });
  const notes = (phone: boolean) => eventNotes(s, eventsOf(scene, s), m.stage, phone).map(({ links, ...n }) => ({ ...n, links: links.map(({ press, text, name }) => ({ press, text, name })) }));
  const ends = endsOf(s, null, null), { heights, ...light } = lightOf(s, m.stage, m.line, ends), sign = signOf(s), airports = m.bare ? [] : footOf(s, m.stage, m.line, ends, { from: null, to: null }, { lost, top: m.values, modes }).map((a) => ({ ...a, drawing: 'airfield' }));
  return JSON.parse(JSON.stringify({
    ...(m.step && { act: m.step.act ?? undefined, steps: { wide: under(false), ...(JSON.stringify(under('small')) !== JSON.stringify(under(false)) && { small: under('small') }), phone: under(true) }, moves: m.step.moves && { ...m.step.moves, work: m.step.work } }), ...(m.route !== null && { route: m.route }),
    ...(m.apps && { apps: m.apps }), title: m.list.title, ...(isFlying(m.stage) && !m.step && !m.bare && { flying: true }), places, header: { callsign: callsign ?? undefined, from, to, free: free ?? undefined, meta, clock, old: lost }, net: { state, text, short, old: stale || undefined, work: !stale },
    ...(sign && { sign: { icon: sign.icon, text: sign.text, tone: sign.tone } }), sentence: sentence && said(sentence), ...(m.going && { going: { words: m.going.words, presses: m.going.presses.map(({ press, label }) => ({ press, label })), ...(m.going.where && { where: { ...m.going.where, args: undefined }, typed: 'XQQQ', unknown: said(unknownHere('XQQQ', true)) }) } }),
    ...(m.step?.questions ? { questions: m.step.questions.map((q, i) => ({ key: q.key, sentence: said(q.sentence), note: notesDrawn[i] })) } : { note: { ...notesDrawn[0], ...(m.step && sentence && !m.going && { asked: true }) } }),
    lead: props.find((x) => x.lead)?.p, values: props.filter((x) => !x.lead).map((x) => x.p),
    buttons: m.step?.questions ? (['quiet', 'link'] as const).flatMap((kind) => drawn(kind, buttons[kind])) : [],
    ...(halt && { stop: one(halt) }), ...(awayOf(asked) && { edge: one(awayOf(asked)!) }),
    atc: atc && { ...valueProps(atc.value, s.now, lost), more: { press: 'more.value', open: false } }, next: atc?.next ?? null, waits: moreOf(s, lost).count ?? undefined, calls, clear: clear && { label: clear.label, press: clear.press, disabled: clear.disabled },
    outs: ways.outs.map(goes), menu: ways.menu.map(goes),
    lists: Object.fromEntries([...m.values, ...(atc ? [atc.value] : [])].map((v) => [v.wire, parted(v.more)])), stops: Object.fromEntries(Object.entries(m.stops).map(([id, list]) => [id, parted(list)])), line: picture.model, label: picture.label, list: [...picture.list, ...(light.mark ? [light.mark.time] : [])],
    ...(!m.bare && notes(false).length > 0 && { notes: { wide: notes(false), phone: notes(true) } }),
    around: { ...(m.stage === 'prepare' && flightTime(s) && { time: flightTime(s) }), sky: { dark: skyAcross('dark', heights), light: skyAcross('light', heights) }, light, ground: m.stage === 'prepare', airports, events: footEvents(eventsOf(scene, s), flightNow(s, m.stage), airlineName(s)), modes },
  }, (key, value) => (key === 'ofp' && value ? '#' : value)));
}

for (const [scene, told] of Object.entries(stageViews)) test(`${scene}: the scene has the data of the page, and draws what the page draws`, async () => {
  const file = new URL(`../../../../../design-system/line/scenes/${scene}.json`, import.meta.url);
  const now = Object.fromEntries(Object.entries(told).map(([view, make]) => [view, dataOf(scene, make())]));
  if (process.env.UPDATE_SCENES) writeFileSync(file, `${JSON.stringify(now, null, 1)}\n`);
  assert.deepEqual(JSON.parse(readFileSync(file, 'utf8')), now, 'write it anew with UPDATE_SCENES=1');
  const { default: Scene, views } = await source(`/src/ui/gallery/scenes/${scene}.tsx`);
  assert.deepEqual(views.filter((v: string) => scene !== 'going' || v !== 'unknown'), Object.keys(told), 'a code nobody knows stands in the page after a press only');
  // Each mark has names of its own, and the page draws the type's own aircraft, on its own wheels, where the scene has one for all.
  const plain = (shell: Element) => {
    const copy = shell.cloneNode(true) as Element, aircraft = copy.querySelector('.wl-aircraft');
    aircraft?.replaceChildren();
    // "More" is no part of the stage: LineApp gives it to every head and bar, and the scene around draws it.
    for (const more of copy.querySelectorAll('.wl-header__more, .wl-nav-rail__more')) more.remove();
    aircraft?.setAttribute('transform', aircraft.getAttribute('transform')!.replace(/ scale.*/, '').replace(/(translate\(\S+) \S+\)/, '$1)'));
    // Where a warning starts depends on the nose of the drawing.
    for (const path of copy.querySelectorAll(':is([data-kind="turbulence"], [data-kind="storms"]) path')) path.removeAttribute('d');
    // The page stands still here, the scene moves.
    for (const arrow of copy.querySelectorAll('.wl-wind-arrow, .wl-conditions')) { arrow.removeAttribute('data-move'); arrow.removeAttribute('style'); }
    for (const link of copy.querySelectorAll('a[href]')) link.setAttribute('href', 'https://example.test/');
    return copy.outerHTML.replace(/(id="|url\(#)[^")]*/g, '$1').split(/(?=<)/);
  };
  for (const [view, make] of Object.entries(told)) {
    const [snapshot, lost, modes]: [Snapshot, boolean, Modes?] = make();
    write('weatherFrom', modes?.from ?? null);
    write('weatherTo', modes?.to ?? null);
    const { page, end } = await openLine(snapshot, { lost, lists: { view: () => new Promise(() => {}), profiles: () => new Promise(() => {}), events: async () => eventsOf(scene, snapshot) } });
    // The foot has the events a moment after the line.
    await tick();
    const drawn = plain(page.find('.wl-app-shell'));
    end();
    const place = document.body.appendChild(document.createElement('div')), root = createRoot(place);
    act(() => root.render(createElement(Scene, { view })));
    assert.deepEqual(plain(place.querySelector('.wl-app-shell')!), drawn, view);
    act(() => root.unmount());
  }
});
