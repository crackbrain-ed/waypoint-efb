import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, beforeEach, test } from 'node:test';
import { act, close, createElement, createRoot, document, media, render, source, window } from './testing/dom.ts';
import { load } from './testing/snapshots.ts';
import type { AskProps } from './askProps.ts';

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
  for (const file of ['FlightScreen', 'FlightBand', 'OpenLeg', 'LegInstrument', 'SpeedTape', 'AircraftShape', 'WeatherCard', 'LegBoxes', 'AskCard', 'AskPresses', 'HeaderMenus', 'TicketStep', 'BoardingPass', 'GateChip', 'Header']) {
    const text = readFileSync(new URL(`./components/${file}.tsx`, import.meta.url), 'utf8');
    assert.doesNotMatch(text, /dangerouslySetInnerHTML|innerHTML|outerHTML|insertAdjacentHTML|\beval\(|new Function/, file);
  }
});
