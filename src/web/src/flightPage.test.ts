import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, beforeEach, test } from 'node:test';
import { act, close, createElement, createRoot, document, media, render, source, window } from './testing/dom.ts';
import { load, names } from './testing/snapshots.ts';
import { frame } from './testing/skeleton.ts';
import type { AskProps } from './askProps.ts';
import type { Snapshot } from './state.ts';

after(close);
beforeEach(() => { media.phone = false; });
const press = (node: Element, detail = 0) => act(() => { node.dispatchEvent(new window.MouseEvent('click', { bubbles: true, cancelable: true, detail })); });
const f6 = () => act(() => { document.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'F6', bubbles: true, cancelable: true })); });

/** A card by itself, with what it says put in by hand. */
async function card(says: Partial<AskProps>) {
  const { AskCard } = await source('/src/components/AskCard.tsx');
  const host = document.body.appendChild(document.createElement('main'));
  host.innerHTML = '<h1 tabindex="-1">Flight</h1><button>Before</button><div></div>';
  const root = createRoot(host.lastElementChild!);
  await act(async () => { root.render(createElement(AskCard, { says: { tool: null, title: 'An ask', line: 'Its line.', actions: [], ...says } })); });
  return { host, all: (s: string) => [...host.querySelectorAll<HTMLElement>(s)], gone: () => act(async () => { root.render(null); }), done: () => act(async () => { root.unmount(); host.remove(); }) };
}

test('a card that has just come takes no press from a pointer, and one from the keyboard at once', async () => {
  let went = 0;
  const c = await card({ actions: [{ words: 'Go', primary: true, go: () => { went++; } }] });
  const go = c.all('.wp-button--primary')[0];
  await press(go, 1);
  assert.equal(went, 0);
  await press(go, 0);
  assert.equal(went, 1);
  await act(() => new Promise<void>((r) => setTimeout(r, 420)));
  await press(go, 1);
  assert.equal(went, 2);
  await c.done();
});

test('F6 goes into the card and back, and a card that goes gives the focus back to where it came from', async () => {
  const c = await card({ actions: [{ words: 'Go', primary: true, go: () => {} }] });
  const before = c.all('button')[0];
  before.focus();
  await f6();
  assert.equal(document.activeElement!.textContent, 'Go');
  await f6();
  assert.equal(document.activeElement, before);
  await f6();
  await c.gone();
  assert.equal(document.activeElement, before);
  await c.done();
});

test('the card never takes the focus as it comes; without a place to go back to it is the page\'s title', async () => {
  const c = await card({ actions: [{ words: 'Go', primary: true, go: () => {} }] });
  assert.equal(document.activeElement, document.body);
  await f6();
  await c.gone();
  assert.equal(document.activeElement!.tagName, 'H1');
  await c.done();
});

test('on the phone a press that can not be taken back asks once more, and Go back asks nothing', async () => {
  const said = async (phone: boolean) => {
    media.phone = phone;
    let went = 0;
    const c = await card({ actions: [{ words: 'Skip the plan', icon: 'skipped', again: true, go: () => { went++; } }] });
    await press(c.all('.ol-ask__actions button')[0]);
    const asked = c.all('.ol-ask__actions')[0].textContent!;
    const straight = went;
    if (phone) {
      await press(c.all('.ol-ask__actions button')[0]);
      assert.equal(went, 0);
      await press(c.all('.ol-ask__actions button')[0]);
      await press(c.all('.ol-ask__actions .wp-button--primary')[0]);
      assert.equal(went, 1);
    }
    await c.done();
    return [straight, asked];
  };
  assert.deepEqual(await said(true), [0, "Skip the plan? It can't be taken back.Go backSkip the plan"]);
  assert.deepEqual(await said(false), [1, 'Skip the plan']);
});

test('a new ask is read out once, politely, and a countdown at once', async () => {
  const { AskSaid } = await source('/src/components/AskCard.tsx');
  const host = document.body.appendChild(document.createElement('div'));
  const root = createRoot(host);
  const show = (id: string | null, words: string, now = false) => act(async () => { root.render(createElement(AskSaid, { id, words, now })); });
  const region = () => [host.firstElementChild!.getAttribute('aria-live'), host.textContent];
  await show(null, '');
  await show('connect', 'Connect. Press it.');
  assert.deepEqual(region(), ['polite', 'Connect. Press it.']);
  await show('connect', 'Connect. Still here.');
  assert.equal(host.textContent, '', 'the same ask in other words is not read again');
  await show('count', 'Connecting in 9.', true);
  assert.deepEqual(region(), ['assertive', 'Connecting in 9.']);
  await act(async () => { root.unmount(); host.remove(); });
});

test('the pass tears only where the pilot saw it at the stand', async () => {
  const page = render(load('vatsim-ready'));
  assert.equal(page.all('.ol-pass').length, 1);
  page.update(load('vatsim-taxi-out'));
  assert.equal(page.app.parentElement!.querySelectorAll('.ol-torn').length, 1);
  assert.equal(page.app.parentElement!.querySelector('.ol-torn')!.getAttribute('aria-hidden'), 'true');
  page.unmount();
  const later = render(load('vatsim-taxi-out'));
  assert.equal(later.app.parentElement!.querySelectorAll('.ol-torn').length, 0);
  later.unmount();
});

const evil = '<b>bold</b><script>alert(1)</script><a href="https://example.com">here</a>';

test('words from outside are text: a tag in them makes no element', () => {
  for (const name of ['vatsim-briefing', 'vatsim-approach', 'plan-cruise', 'vamsys-window-working', 'vatsim-ready'] as const) {
    const s = load(name);
    const flight = s.flight!;
    for (const w of [flight.weather?.departure, flight.weather?.arrival]) if (w) Object.assign(w, { text: evil, why: evil });
    for (const a of flight.asks ?? []) Object.assign(a, { title: evil, line: evil });
    if (flight.plan) Object.assign(flight.plan, { registration: evil, aircraftIcao: evil });
    for (const l of flight.brief?.lines ?? []) Object.assign(l, { text: evil, strong: evil, more: [evil] });
    if (flight.warning) flight.warning.near = evil;
    if (flight.network) flight.network.callsign = evil;
    for (const o of [...(flight.network?.departure?.online ?? []), ...(flight.network?.arrival?.online ?? [])]) o.name = evil;
    const page = render(s);
    const root = page.app.parentElement!;
    assert.ok(root.textContent!.includes('<script>'), name);
    assert.equal(root.querySelectorAll('script, a[href*="example.com"]').length, 0, name);
    assert.equal([...root.querySelectorAll('b')].filter((b) => b.textContent === 'bold').length, 0, name);
    page.unmount();
  }
});

test('no part of the flight page puts markup in by itself', () => {
  for (const file of ['FlightScreen', 'FlightBand', 'OpenLeg', 'LegInstrument', 'SpeedTape', 'AircraftShape', 'WeatherCard', 'LegBoxes', 'AskCard', 'AskPresses', 'HeaderMenus', 'TicketStep', 'BoardingPass', 'GateChip', 'Header', 'BriefBox', 'PrepareSections', 'VitalBox', 'ProfileChart']) {
    const text = readFileSync(new URL(`./components/${file}.tsx`, import.meta.url), 'utf8');
    assert.doesNotMatch(text, /dangerouslySetInnerHTML|innerHTML|outerHTML|insertAdjacentHTML|\beval\(|new Function/, file);
  }
  // X27: the top layer moves and shows a popover's box, never writes what is in it.
  for (const file of ['topLayer.ts', 'usePopups.ts', 'components/Tip.tsx', 'components/Measure.tsx', 'components/AskQueue.tsx']) {
    const text = readFileSync(new URL(`./${file}`, import.meta.url), 'utf8');
    assert.doesNotMatch(text, /dangerouslySetInnerHTML|innerHTML|outerHTML|insertAdjacentHTML|\beval\(|new Function/, file);
  }
});

/** Off VATSIM without having chosen it, beside an ask of the core. */
const offBeside = (): Snapshot => {
  const s = load('vatsim-taxi-out-connect');
  s.flight!.away = {
    step: 'away', since: s.now, offline: true, callsign: 'WPT101', type: 'XTWN', here: null, online: null, observer: null, squawk: null,
    mine: null, theirs: null, line: null, button: null, fileByHand: false, notSaved: false, byHand: false, unasked: true,
  };
  return s;
};

test('the card follows the header, and what waits behind it can be brought forward and back', () => {
  const page = render(offBeside());
  const [header, card] = [page.find('.wp-flight-header'), page.find('.ol-ask')];
  assert.equal(header.nextElementSibling, card);
  const now = () => page.all('.wp-ask-queue__item[data-state="current"] .wp-ask-queue__title').map((t) => t.textContent);
  const title = () => page.text('.ol-ask__title');
  const away = title();
  assert.deepEqual(now(), [away]);
  assert.match(page.text('.ol-ask .ol-ask__more'), /^1more for you$/);
  page.click('.ol-ask .ol-ask__more');
  page.click('.wp-ask-queue__item[data-state="later"] button');
  assert.notEqual(title(), away);
  assert.deepEqual(now(), [title()]);
  page.click('.wp-ask-queue__item[data-state="later"] button');
  assert.equal(title(), away);
  page.unmount();
});

test('the list under More is opened by a trigger of its own, and Escape gives the focus back to More', () => {
  const s = load('vatsim-taxi-out-connect');
  s.flight!.quiet = true;
  const page = render(s);
  page.click('.ol-more');
  const item = page.button('Asks and steps in this flight');
  // A press on something that is no trigger closes what is open.
  assert.deepEqual([item.getAttribute('aria-controls'), item.hasAttribute('aria-expanded')], ['ask-queue', true]);
  page.click(item);
  assert.equal(page.find('#ask-queue').hidden, false);
  act(() => { document.dispatchEvent(new window.KeyboardEvent('keydown', { key: 'Escape', bubbles: true })); });
  assert.equal(page.find('#ask-queue').hidden, true);
  assert.ok(document.activeElement!.classList.contains('ol-more'));
  page.unmount();
});

test('the next waypoints stand in the climb only, without the tops, and the wait for the aircraft is said', () => {
  const route = (name: Parameters<typeof load>[0]) => {
    const page = render(load(name));
    const names = page.all('[aria-label="Route ahead"] .wp-ahead__name').map((n) => n.textContent);
    page.unmount();
    return names;
  };
  const fixes = load('vatsim-climb').flight!.place as { upcoming: { ident: string }[] };
  const wanted = fixes.upcoming.map((f) => f.ident).filter((i) => i !== 'TOC' && i !== 'TOD').slice(0, 3);
  assert.ok(wanted.length > 0);
  assert.deepEqual(route('vatsim-climb'), wanted);
  assert.deepEqual(route('vatsim-cruise'), []);
  const waiting = render(load('resume-waiting'));
  assert.match(waiting.all('[aria-live]').map((e) => e.textContent).join('|'), /Load your aircraft at the last position/);
  waiting.unmount();
});

type PlanStage = 'plan-climb' | 'plan-cruise' | 'plan-descent' | 'plan-approach' | 'plan-on-stand';
const booked = (name: PlanStage, type: string | null, from: 'pilot' | 'plan' | 'sim' = 'pilot'): Snapshot => {
  const s = load(name);
  s.flight!.values!.aircraftType = { ...s.flight!.values!.aircraftType!, value: type, source: from as 'pilot' };
  return s;
};
const until = async (done: () => boolean) => {
  for (let i = 0; i < 200 && !done(); i++) await act(() => new Promise<void>((r) => setTimeout(r, 10)));
  assert.ok(done());
};
/** The first outline of the plane that stands for every type nobody knows. */
const GENERAL = 'M-15.5';

test('the booked type is drawn at every stage, held as the stage says, with its wheels only on the ground', async () => {
  const table: [PlanStage, RegExp, boolean][] = [
    ['plan-climb', /rotate\(-8\)/, false], ['plan-cruise', /rotate\(-90\)/, false], ['plan-descent', /rotate\(3\)/, false],
    ['plan-approach', /rotate\(-90\)/, false], ['plan-on-stand', /rotate\(0\)/, true],
  ];
  for (const [name, transform, ground] of table) {
    const page = render(booked(name, 'A320'));
    await until(() => page.all('.ol-instr .ol-acf').length === 1 && !page.find('.ol-instr .ol-acf').innerHTML.includes(GENERAL));
    assert.match(page.find('.ol-instr .ol-acf').getAttribute('transform')!, transform, name);
    assert.equal(page.all('.ol-instr .ol-acf path').length > 1, ground, name);
    page.unmount();
  }
});

test("the general plane stands for no type, one nobody knows, and the sim's own", async () => {
  const sim = booked('plan-climb', 'A333', 'sim');
  sim.flight!.plan!.aircraftIcao = 'XTWN';
  for (const s of [...[null, 'ZZZZ', '../a320', '<svg onload=x>', '__proto__', ''].map((type) => booked('plan-climb', type)), sim]) {
    s.flight!.plan!.aircraftIcao = 'XTWN';
    const page = render(s);
    await act(() => new Promise<void>((r) => setTimeout(r, 30)));
    assert.ok(page.find('.ol-instr .ol-acf').innerHTML.includes(GENERAL), String(s.flight!.values!.aircraftType!.value));
    page.unmount();
  }
});

test("the sim's fuel is never shown, with a plan or without", () => {
  for (const name of names) {
    const s = load(name);
    s.values.fuel = { ...s.values.fuel, value: 1234567, state: 'ok' };
    if (s.flight?.figures.touchdown) s.flight.figures.touchdown.fuelKg = 1234567;
    if (s.flight) s.flight.figures.fuelUsedKg = 1234567;
    const page = render(s);
    assert.doesNotMatch(page.app.textContent!, /1,234,567/, name);
    page.unmount();
  }
});

test('V8, risk 2: a type nobody knows gives the position, and an odd type or name is text', () => {
  for (const type of ['ZZZZ', '__proto__', '', evil]) {
    const s = booked('plan-approach', type, 'sim');
    s.values.flaps = { ...s.values.altitude, value: 2, state: 'ok', reason: null };
    s.values.flapPositions = { ...s.values.flaps, value: 5 };
    s.values.flapName = { value: null, state: 'unavailable', at: s.values.altitude.at, reason: 'noNames' };
    const flaps = (page: ReturnType<typeof render>) => page.all('.ol-values .wp-vital').find((v) => v.querySelector('.wp-vital__label')!.textContent === 'Flaps')!;
    const page = render(s);
    assert.equal(flaps(page).querySelector('.wp-vital__value')!.textContent, 'Position 2 of 5', type);
    page.unmount();
    s.values.flapName = { ...s.values.flaps, value: evil };
    const odd = render(s);
    assert.equal(flaps(odd).querySelector('.wp-vital__value')!.textContent, evil);
    assert.equal(flaps(odd).querySelectorAll('b, script, a').length, 0);
    odd.unmount();
  }
});

test('V8, risk 3: the tape draws the Mach number under the airspeed, and nothing for a broken one', () => {
  const texts = (mach: unknown) => {
    const s = load('plan-cruise');
    s.values.pressureAltitude = { ...s.values.altitude, value: 36000 };
    s.values.mach = { ...s.values.altitude, value: mach as number };
    const page = render(s);
    const found = page.all('.ol-instr svg > g > text').map((t) => t.textContent);
    const label = page.find('.ol-instr__svg').getAttribute('aria-label')!;
    page.unmount();
    assert.ok(found.includes('IAS'));
    assert.doesNotMatch(found.join(' ') + label, /NaN|undefined|null|Infinity/);
    return found.filter((t) => t!.startsWith('M '));
  };
  assert.deepEqual(texts(0.78), ['M .78']);
  for (const odd of [null, -0.2, Number.NaN, 9, '0.78']) assert.deepEqual(texts(odd), [], String(odd));
});

test('V8: the frames say flaps, autopilot and Mach as the page does', () => {
  const label = (v: Element) => v.querySelector('.wp-vital__label')!.textContent!;
  const said = (v: Element) => [v.querySelector('.wp-vital__value')!.textContent, v.querySelector('.wp-vital__plan')?.textContent ?? null, v.getAttribute('data-state')];
  const of = (root: Element, name: string) => [...root.querySelectorAll('.ol-values .wp-vital')].filter((v) => label(v) === name).map(said)[0];
  const reading = (s: Snapshot, key: string, value: string | number | boolean | null, reason = 'notReported') => { s.values[key] = { value, state: value === null ? 'unavailable' : 'ok', at: s.values.altitude.at, reason: value === null ? reason : null }; };
  const cases: [string, PlanStage | 'vatsim-climb', Record<string, string | number | boolean | null>][] = [
    ['17 f10', 'plan-approach', { flaps: 3, flapName: '2', flapPositions: 5, autopilot: true }],
    ['17 f41', 'plan-approach', { flaps: 3, flapName: null, flapPositions: 5, autopilot: null }],
    ['17 f42', 'plan-descent', { flaps: null, flapName: null, autopilot: false }],
    ['17 f8', 'plan-descent', { flaps: 0, flapName: '0', autopilot: true }],
  ];
  for (const [id, name, given] of cases) {
    const s = load(name);
    for (const [key, value] of Object.entries(given)) reading(s, key, value);
    const page = render(s);
    for (const tile of ['Flaps', 'Autopilot']) assert.deepEqual(of(page.app, tile), of(frame(id), tile), `${id} ${tile}`);
    page.unmount();
  }
  // Flown by hand so far: a 0 nobody proved, in the climb.
  const s = load('plan-climb');
  reading(s, 'autopilot', null, 'notDriven');
  const page = render(s);
  assert.deepEqual(of(page.app, 'Autopilot'), of(frame('17 f45'), 'Autopilot'));
  page.unmount();
  assert.ok(frame('17 f7').querySelector('.ol-instr')!.textContent!.includes('M .78'));
  assert.doesNotMatch(frame('17 f42').querySelector('.ol-instr')!.textContent!, /M \./);
});
