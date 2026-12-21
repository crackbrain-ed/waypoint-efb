// From and To on Fly, and what belongs to which scenario: one test for each fault that was found.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { planElsewhere } from './flyModel.ts';
import type { AirlineLists, Snapshot } from './state.ts';
import { airport, names, network, press, routeOf as route, type } from './testing/airports.ts';
import { act, close, render, type Page } from './testing/dom.ts';
import { entry, planned } from './testing/start.ts';

after(close);
const tick = () => act(async () => {});

const ready = (page: Page) => page.find('.fx-dispatch').getAttribute('aria-disabled') === 'false';
const flownRows = (page: Page) => page.all('.fx-group').filter((g) => /^Flown before/.test(g.querySelector('.fx-cap')!.textContent!))
  .flatMap((g) => [...g.querySelectorAll('.fx-row__name b')].map((b) => b.textContent));

function simbrief(offer: Partial<NonNullable<Snapshot['offer']>> = {}, setup: Partial<Snapshot['setup']> = {}) {
  const snapshot = planned({ aircraft: [entry('X-EXMP', 'XTWN')], lastFlown: 'X-EXMP', from: { icao: 'XEXA', source: 'sim' }, ...offer });
  snapshot.setup = { ...snapshot.setup, simbrief: 'saved', vatsim: 'saved', featured: 'simbriefOffline', ...setup };
  return snapshot;
}
const flown = [
  { from: 'XEXA', to: 'XEXC', times: 4, last: '2025-12-12', blockMinutes: 85 },
  { from: 'XEXA', to: 'XEXE', times: 1, last: '2025-12-02', blockMinutes: null },
];
const plan = {
  id: '900000007', from: 'XEXA', to: 'XEXD', madeAt: '2026-01-10T09:52:00Z', callsign: 'XMP77', aircraftIcao: 'XTWN', registration: 'X-EXMP',
  departs: '2026-01-10T10:30:00Z', blockMinutes: 95,
};
const lists: AirlineLists = JSON.parse(readFileSync(new URL('../../../tests/fixtures/airline/ready.json', import.meta.url), 'utf8'));

test('F1: four letters of a name are not an airport: nothing is taken while typing, and an unknown code is said', async () => {
  const page = render(simbrief());
  type(page, '#fly-to', 'zzzz');
  assert.equal(ready(page), false);
  assert.doesNotMatch(route(page), /ZZZZ/);
  const real = globalThis.fetch;
  globalThis.fetch = (async (url: string) => new Response(url.includes('/names') ? '{}' : '[]', { status: 200, headers: { 'Content-Type': 'application/json' } })) as typeof fetch;
  press(page, '#fly-to', 'Enter');
  await tick();
  await tick();
  globalThis.fetch = real;
  assert.match(page.text('#fly-to-note'), /wayPoint doesn't know ZZZZ\./);
  assert.equal(ready(page), false);
  // A code the directory knows is taken on Enter, in small letters too.
  airport(page, '#fly-to', 'xexb');
  assert.ok(ready(page));
  assert.match(route(page), /XEXB/);
  page.unmount();
});

test('F2: clearing the box clears the airport on the pass too, by hand and by its clear button', () => {
  const page = render(simbrief({ flown }));
  page.click(page.all('.fx-row[role="radio"]').find((r) => /XEXC/.test(r.textContent!))!);
  assert.ok(ready(page));
  type(page, '#fly-to', 'XEX');
  type(page, '#fly-to', '');
  assert.doesNotMatch(route(page), /XEXC/);
  assert.equal(ready(page), false);
  airport(page, '#fly-to', 'XEXB');
  assert.ok(ready(page));
  page.click(page.button('Clear To'));
  assert.doesNotMatch(route(page), /XEXB/);
  assert.equal(ready(page), false);
  page.unmount();
});

test('F3: From and To are two fields with their own labels, and typing in one leaves the other', () => {
  const page = render(simbrief());
  assert.deepEqual(page.all('.wp-airport-field__label').map((l) => l.textContent), ['From', 'To']);
  airport(page, '#fly-to', 'XEXB');
  type(page, '#fly-from', 'Tes');
  assert.match(route(page), /^From Tes .*XEXB/);
  assert.doesNotMatch(route(page), /^From XEXA/);
  assert.equal(ready(page), false);
  airport(page, '#fly-from', 'XEXC');
  assert.match(route(page), /XEXC.*XEXB/);
  assert.ok(ready(page));
  page.unmount();
});

test('F4: SimBrief with From and To the same airport is refused in words; a free flight may come back', async () => {
  const page = render(simbrief());
  airport(page, '#fly-to', 'XEXA');
  assert.equal(ready(page), false);
  assert.match(page.text('#fly-to-note'), /From and To are the same airport\. SimBrief needs two\./);
  page.click(page.find('.fx-dispatch'));
  assert.deepEqual(page.started, []);
  page.click(page.button('Free flight'));
  airport(page, '#fly-to', 'XEXA');
  assert.ok(ready(page));
  page.unmount();
});

test('F5: From has one source in each scenario: the airline for its flights, the field for SimBrief', async () => {
  const snapshot = simbrief({}, { airline: 'saved', featured: 'simbriefOffline', bookForMe: true });
  const view = { ...lists, from: 'XEXC' };
  const answered = async () => view;
  const page = render(snapshot, { lists: { read: answered, view: answered, show: answered, choose: answered } });
  await tick();
  // SimBrief: where the aircraft stands, and no list that departs from somewhere else.
  assert.match(route(page), /^From XEXA/);
  assert.equal(page.all('.fx-row__meta').filter((m) => /XAMPLE10/.test(m.textContent!)).length, 0);
  assert.match(page.text('#fly-from-note'), /where your aircraft stands/);
  page.click(page.button('vAMSYS'));
  await tick();
  assert.match(route(page), /^XEXC.*where Example Air has you.*comes from the flight you pick/);
  // From is the airline's to say; To is where the flight is looked for.
  assert.deepEqual(page.all('.fx-pass input').map((i) => i.id), ['fly-to']);
  page.unmount();
});

test('F6: nothing typed in one scenario shows in another, and each has its own back', () => {
  const page = render(simbrief());
  airport(page, '#fly-to', 'XEXB');
  page.click(page.button('Free flight'));
  assert.doesNotMatch(route(page), /XEXB/);
  airport(page, '#fly-to', 'XEXC');
  page.click(page.button('SimBrief'));
  assert.match(route(page), /XEXB/);
  page.click(page.button('Free flight'));
  assert.match(route(page), /XEXC/);
  page.unmount();
});

test('F6: a plan that is used writes nothing into what was typed', async () => {
  const page = render(simbrief({ plan }));
  airport(page, '#fly-to', 'XEXB');
  page.click(page.button('Use this plan'));
  assert.match(route(page), /XEXA.*plan.*XEXD.*plan/);
  assert.equal(page.all('#fly-to').length, 0);
  assert.equal(page.text('.fx-pass__flight b'), 'XMP77');
  page.click(page.button('Dispatch'));
  await tick();
  assert.deepEqual([page.started[0].planId, page.started[0].to, page.started[0].callsign], ['900000007', 'XEXD', 'XMP77']);
  page.click(page.button("Don't use it"));
  assert.match(route(page), /XEXB/);
  page.click(page.button('Dispatch'));
  await tick();
  assert.deepEqual([page.started[1].planId, page.started[1].to, page.started[1].callsign], [undefined, 'XEXB', '']);
  page.unmount();
});

test('F6: the plan card says when it was made, and warns when it starts somewhere else', () => {
  const page = render(simbrief({ plan: { ...plan, from: 'XEXC', madeAt: '2026-01-08T09:52:00Z' } }));
  const card = page.text('[aria-label="Your SimBrief plan"]');
  assert.match(card, /Made 8 Jan/);
  assert.match(card, /XEXC/);
  assert.match(page.text('.fx-plan__warn'), /XEXA/);
  page.unmount();
});

test('the last landing is neither offered nor warned of while the sim has a flight loaded; with the sim off it is', () => {
  const landed = { from: { icao: 'XEXD', source: 'lastFlight' as const }, plan: { ...plan, from: 'XEXA' } };
  let page = render(simbrief(landed));
  assert.equal(page.find<HTMLInputElement>('#fly-from').value, '');
  assert.ok(!page.all('button').some((b) => /Back to XEXD/.test(b.textContent! + (b.title ?? ''))));
  assert.equal(page.all('.fx-plan__warn').length, 0);
  assert.doesNotMatch(page.text('.fx-content'), /landed last/);
  page.unmount();
  const off = simbrief(landed);
  off.sim = { ...off.sim, state: 'off', flightLoaded: false };
  page = render(off);
  assert.equal(page.find<HTMLInputElement>('#fly-from').value, 'XEXD');
  assert.match(page.text('#fly-from-note'), /where you landed last/);
  assert.equal(page.text('.fx-plan__warn'), 'It departs XEXA. You landed last at XEXD.');
  page.unmount();
});

test('a plan from an airport near the aircraft is no mismatch', () => {
  const at = { icao: 'XEXA', source: 'sim' as const };
  const from = { ...plan, from: 'XEXB' };
  assert.equal(planElsewhere(from, at, ['XEXA', 'XEXB']), null);
  assert.equal(planElsewhere(from, at, ['XEXA']), 'It departs XEXB. Your aircraft stands at XEXA.');
  assert.equal(planElsewhere(from, at), 'It departs XEXB. Your aircraft stands at XEXA.');
});

test('F7: what is typed filters "Flown before" by code and by name, as it filters the airline list', () => {
  const page = render(simbrief({ flown }));
  assert.deepEqual(flownRows(page), ['XEXC', 'XEXE']);
  type(page, '#fly-to', 'mock');
  assert.deepEqual(flownRows(page), ['XEXE']);
  type(page, '#fly-to', '');
  assert.deepEqual(flownRows(page), ['XEXC', 'XEXE']);
  page.unmount();
});

test('F8: on a phone what is picked comes before the pass, and Dispatch is in a strip that stays in sight', () => {
  const css = readFileSync(new URL('./fly.css', import.meta.url), 'utf8');
  assert.doesNotMatch(css, /order: -1/);
  assert.match(css, /\.fx-strip \{\s*position: sticky; bottom:/);
  const page = render(simbrief());
  const at = (selector: string) => page.all('.fx-content *').indexOf(page.find(selector));
  // How you fly, what there is to pick, then the flight with its two fields and Dispatch.
  const order = ['[aria-label="Kind of flight"]', '.fx-split__pick', '.fx-pass', '#fly-from', '#fly-to', '.fx-dispatch'].map(at);
  assert.deepEqual(order, [...order].sort((a, b) => a - b));
  page.unmount();
});

test('F9: From and To swap, and one press brings back where the aircraft stands', () => {
  const page = render(simbrief());
  airport(page, '#fly-to', 'XEXB');
  page.click(page.button('Swap From and To'));
  assert.match(route(page), /XEXB.*XEXA/);
  page.click(page.button('Swap From and To'));
  page.click(page.button('Clear From'));
  assert.match(route(page), /^From wayPoint can’t tell|^From Back to XEXA/);
  assert.equal(page.find<HTMLInputElement>('#fly-from').value, '');
  page.click(page.button('Back to XEXA, where your aircraft stands'));
  assert.match(route(page), /XEXA.*XEXB/);
  page.unmount();
});

test('F10: Enter in a field never presses Dispatch, and Escape only shuts its list', async () => {
  const page = render(simbrief());
  type(page, '#fly-to', 'XEXB');
  for (const key of ['Escape', 'Enter', 'Enter', 'Enter']) press(page, '#fly-to', key);
  await tick();
  assert.deepEqual(page.started, []);
  assert.match(route(page), /XEXB/);
  page.unmount();
});

test('each scenario shows its own content only, and its own chain, online and offline', async () => {
  const snapshot = simbrief({ flown, plan }, { airline: 'saved', bookForMe: true, makePlan: true, fileForMe: true });
  const answered = async () => lists;
  const page = render(snapshot, { lists: { read: answered, view: answered, show: answered, choose: answered } });
  await tick();
  const shown = () => ({
    fields: page.all('.wp-airport-field').length, flown: flownRows(page).length,
    plan: page.all('.fx-plan').length, net: page.all('.fx-card[data-chosen] [aria-label^="Network for"]').length,
    chain: page.all('.fx-pass .fx-chain__name').map((n) => n.textContent).join(' '),
  });
  const none = { fields: 0, flown: 0, plan: 0, net: 1 };
  network(page, 'SimBrief', 'Offline');
  assert.deepEqual(shown(), { ...none, fields: 2, flown: 2, plan: 1, chain: 'Plan Start' });
  network(page, 'SimBrief', 'VATSIM');
  assert.deepEqual(shown(), { ...none, fields: 2, flown: 2, plan: 1, chain: 'Plan File Start Connect' });
  // A press on the switch of another card chooses that card with it.
  network(page, 'vAMSYS', 'VATSIM');
  await tick();
  assert.deepEqual(shown(), { ...none, fields: 1, chain: 'Book Plan File Start Connect' });
  network(page, 'vAMSYS', 'Offline');
  assert.deepEqual(shown(), { ...none, fields: 1, chain: 'Book Plan Start' });
  page.click(page.button('Free flight'));
  assert.deepEqual(shown(), { ...none, fields: 2, flown: 2, net: 0, chain: 'Start Track' });
  // Each card kept its own network.
  page.click(page.button('SimBrief'));
  assert.equal(shown().chain, 'Plan File Start Connect');
  page.click(page.button('vAMSYS'));
  await tick();
  assert.equal(shown().chain, 'Book Plan Start');
  page.unmount();
});

test('a scenario that is not set up shows its one connect row instead of content', () => {
  const page = render(simbrief({ flown }, { simbrief: 'none', airline: 'none', vatsim: 'none', featured: 'simbriefVatsim' }));
  const titles = () => page.all('.fx-connect h3').map((t) => t.textContent);
  assert.deepEqual(titles(), ['Connect SimBrief to plan your route']);
  assert.equal(page.all('.wp-airport-field, .fx-list, .fx-here').length, 0);
  page.click(page.button('vAMSYS'));
  assert.deepEqual(titles(), ["Add your airline's vAMSYS site"]);
  page.click(page.button('Free flight'));
  assert.deepEqual(titles(), []);
  assert.equal(page.all('.wp-airport-field').length, 2);
  page.unmount();
});

test('after a cancel what was typed comes back in the scenario it belonged to', () => {
  const kept = { from: 'XEXC', to: 'XEXB', callsign: 'XMP12', registration: 'X-EXMP', aircraftType: 'XTWN' };
  const back = (more: object) => ({ ...kept, departureTime: null, scenario: 'simbriefVatsim', ...more }) as NonNullable<Snapshot['offer']>['kept'];
  let snapshot = simbrief({ kept: back({}) });
  let page = render(snapshot);
  assert.match(route(page), /XEXC.*XEXB/);
  assert.equal(page.text('.fx-pass__flight b'), 'XMP12');
  assert.match(page.text('.fx-facts'), /NetworkVATSIM/);
  page.click(page.button('Free flight'));
  assert.doesNotMatch(route(page), /XEXC|XEXB/);
  page.unmount();
  // The plan that was used comes back as the plan, not as typed fields.
  snapshot = simbrief({ plan, kept: back({ scenario: 'simbriefOffline', planId: plan.id }) });
  page = render(snapshot);
  assert.equal(page.all('.fx-plan[data-used]').length, 1);
  assert.match(route(page), /XEXA.*XEXD/);
  page.click(page.button("Don't use it"));
  assert.doesNotMatch(route(page), /XEXB|XEXC|XEXD/);
  page.unmount();
});

/** The core's answers about airports, each after a moment, until the returned function is called. */
function directory(wait: (q: string) => number = () => 0) {
  const real = globalThis.fetch;
  const all = Object.entries(names).map(([icao, city]) => ({ icao, iata: `Q${icao.slice(2)}`, name: null, city, country: 'Exampleland' }));
  globalThis.fetch = (async (url: string) => {
    const q = new URL(url, 'http://127.0.0.1').searchParams.get('q')?.toLowerCase();
    if (q !== undefined) await new Promise((ok) => { setTimeout(ok, wait(q)); });
    const found = q === undefined ? {} : all.filter((a) => [a.icao, a.iata, a.city, a.country].some((v) => v.toLowerCase().startsWith(q)));
    return new Response(JSON.stringify(found), { status: 200, headers: { 'Content-Type': 'application/json' } });
  }) as typeof fetch;
  return () => { globalThis.fetch = real; };
}
const later = (ms: number) => act(async () => { await new Promise((ok) => { setTimeout(ok, ms); }); });
const value = (page: Page, which: 'from' | 'to') => page.find<HTMLInputElement>(`#fly-${which}`).value;
const listed = (page: Page) => page.all('.wp-airport-suggest__code').map((c) => c.textContent);
const airlineFly = async (view: AirlineLists = lists) => {
  const answered = async () => view;
  const page = render(simbrief({}, { airline: 'saved', featured: 'vamsysVatsim', bookForMe: true }),
    { lists: { read: answered, view: answered, show: answered, choose: answered, aircraft: answered } });
  await tick();
  return page;
};
const flights = (page: Page) => page.all('.fx-list .fx-row[role="radio"]').map((r) => /XAMPLE\d+/.exec(r.textContent!)![0]);

test('F11: an IATA code or a name that only one airport has is taken with Enter, without waiting for the list', async () => {
  const done = directory();
  const page = render(simbrief());
  for (const [typed, code] of [['qxb', 'XEXB'], ['Testf', 'XEXC'], ['demo bay', 'XEXD']]) {
    airport(page, '#fly-to', typed);
    await later(20);
    assert.equal(value(page, 'to'), code, typed);
    assert.ok(ready(page));
  }
  // Several fit: nothing is guessed.
  airport(page, '#fly-to', 'exampleland');
  await later(20);
  assert.equal(page.text('#fly-to-note'), 'Pick one from the list.');
  assert.equal(ready(page), false);
  page.unmount();
  done();
});

test('F12: Enter never takes from the list of the text before', async () => {
  const done = directory((q) => (q === 'xe' ? 0 : 300));
  const page = render(simbrief());
  type(page, '#fly-to', 'xe');
  await later(200);
  assert.equal(listed(page)[0], 'XEXA');
  airport(page, '#fly-to', 'mockh');
  assert.equal(value(page, 'to'), 'mockh');
  await later(350);
  assert.equal(value(page, 'to'), 'XEXE');
  page.unmount();
  done();
});

test('F13: Escape shuts the list, then brings back the airport before, with where it came from', async () => {
  const page = render(simbrief());
  type(page, '#fly-from', 'tes');
  press(page, '#fly-from', 'Escape');
  assert.equal(value(page, 'from'), 'tes');
  press(page, '#fly-from', 'Escape');
  assert.equal(value(page, 'from'), 'XEXA');
  assert.match(page.text('#fly-from-note'), /where your aircraft stands/);
  page.unmount();
});

test('F14: a route flown before that is pressed while something is typed stands in the field', () => {
  const page = render(simbrief({ flown }));
  type(page, '#fly-to', 'mockh');
  page.click(page.all('.fx-row[role="radio"]').find((r) => /XEXE/.test(r.textContent!))!);
  assert.equal(value(page, 'to'), 'XEXE');
  assert.ok(ready(page));
  page.unmount();
});

test('F15: a whole known code counts before the field is left', async () => {
  const page = render(simbrief());
  type(page, '#fly-to', 'xexb');
  assert.ok(ready(page));
  page.click(page.find('.fx-dispatch'));
  await tick();
  assert.equal(page.started[0].to, 'XEXB');
  type(page, '#fly-to', 'xexbo');
  assert.equal(ready(page), false);
  page.unmount();
});

test("F16: To on the pass finds the airline's flight by city, code or callsign; there is no other search field", async () => {
  const page = await airlineFly();
  assert.equal(page.all('.fx-split__pick input').length, 0);
  assert.deepEqual(flights(page), ['XAMPLE101', 'XAMPLE102']);
  type(page, '#fly-to', 'sample');
  assert.deepEqual(listed(page), ['XEXB', 'XEXB']);
  assert.equal(page.text('#fly-to-note'), '2 flights match. Pick one on the left.');
  type(page, '#fly-to', '102');
  assert.deepEqual(flights(page), ['XAMPLE102']);
  press(page, '#fly-to', 'Enter');
  assert.match(page.text('.fx-pass__flight'), /^XAMPLE102/);
  assert.equal(value(page, 'to'), 'XEXB');
  assert.deepEqual(flights(page), ['XAMPLE101', 'XAMPLE102']);
  // Typing again and giving up keeps the flight; clearing lets go of it.
  type(page, '#fly-to', 'zz');
  assert.equal(page.text('#fly-to-note'), 'No flight of your airline matches.');
  assert.equal(page.find('.fx-dispatch').getAttribute('aria-disabled'), 'true');
  press(page, '#fly-to', 'Escape');
  press(page, '#fly-to', 'Escape');
  assert.match(page.text('.fx-pass__flight'), /^XAMPLE102/);
  page.click(page.button('Clear To'));
  assert.match(page.text('.fx-pass__flight'), /none picked/);
  // The second row, with the arrows.
  type(page, '#fly-to', 'xexb');
  press(page, '#fly-to', 'ArrowDown');
  press(page, '#fly-to', 'Enter');
  assert.match(page.text('.fx-pass__flight'), /^XAMPLE102/);
  page.unmount();
});
