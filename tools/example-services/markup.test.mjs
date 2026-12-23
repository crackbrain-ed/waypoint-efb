// K24b, X36: the core's answers to an invented airline, planner and network that give markup in every text they can give, drawn
// by the page. tests/fixtures/example-services/marked.json is what the core said; ExampleServicesTests makes it and holds it to that.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { act, close, render as draw, window } from '../../src/web/src/testing/dom.ts';

after(close);

const read = () => JSON.parse(readFileSync(new URL('../../tests/fixtures/example-services/marked.json', import.meta.url), 'utf8'));
const IMG = '<img src=x onerror=alert(1)>', BOLD = '<b onclick=x>y</b>', LOST = '<i onclick=x';
const FILED = BOLD.replaceAll('>', '\u203a');
const tick = () => act(async () => {});
/** The page with the catalogue that names the invented services and their way to fly. */
const render = (snapshot, options = {}) => draw(snapshot, { plugins: async () => read().catalogue, ...options });

/** What the page shows now, once it is sure that no text of a service became a part of the page. */
function shown() {
  const { body } = window.document;
  assert.deepEqual([...body.querySelectorAll('[onerror], [onclick], [src="x"]')].map((e) => e.outerHTML), []);
  const text = body.textContent.replace(/\s+/g, ' ');
  // What stood where only a code can: nowhere, also not in what a picture or a button is called.
  assert.ok(!body.innerHTML.toLowerCase().includes(LOST) && !text.toLowerCase().includes(LOST), text);
  return text;
}

const holds = (text, ...parts) => { for (const part of parts) assert.ok(text.includes(part), `${part}\nis not in\n${text}`); };

/** One moment of the flight, and what is to be read in it. */
const moments = {
  state90: [`Departure filed ${FILED.toUpperCase()}, plan XEXA`, `arrival filed ${FILED.toUpperCase()}, plan XEXB`, `aircraft filed ${FILED.toUpperCase().split('/')[0]}, plan XTWN`,
    `alternate filed ${FILED}, plan ${IMG}`, `plan XAAAB ${IMG} XAAAC`, `Alternate ${IMG}.`, `Tower${BOLD}`],
  state900: [`Route ahead${IMG}`],
  state2540: [`Alternate ${IMG}.`],
  state3590: [],
};
for (const [name, texts] of Object.entries(moments)) {
  test(`the flight at ${name} shows a service's markup as it was typed`, async (t) => {
    const page = render(read()[name]);
    // Also after a failure: a page left standing keeps the run from ending.
    t.after(() => page.unmount());
    await tick();
    holds(shown(), ...texts);
  });
}

test('the debrief is drawn without it', async (t) => {
  const { state3590, debrief } = read();
  const page = render(state3590, { debrief: async () => debrief });
  // Also after a failure: a page left standing keeps the run from ending.
  t.after(() => page.unmount());
  await tick();
  page.click(page.button('Open the debrief'));
  await tick();
  holds(shown(), 'WPT101');
});

test("the airline's flights and aircraft and both lists of events show it as it was typed", async (t) => {
  const { start, lists, events } = read();
  // Fly draws the cards of the ways it knows itself: the invented one would be a free flight there.
  start.setup.featured = 'vamsysVatsim';
  start.offer.from = { icao: 'XEXA', source: 'sim' };
  const answered = async () => lists;
  const page = render(start, { lists: { read: answered, view: answered, show: answered, choose: answered, aircraft: answered, events: async () => events, readEvents: answered, readNetworkEvents: answered } });
  // Also after a failure: a page left standing keeps the run from ending.
  t.after(() => page.unmount());
  await tick();
  await tick();
  page.click(page.all('.fx-row[role=radio]')[0]);
  await tick();
  holds(shown(), `XEXB${IMG} \u00b7 your airline \u00b7 XTWN`);
  page.click(page.all('.fx-chip').find((c) => c.textContent.includes('Pick the aircraft')));
  await tick();
  holds(shown(), `X-EXMP${IMG}`, `The aircraft your airline allows on ${IMG}.`);
  page.click('.fx-events');
  await tick();
  shown();
  assert.deepEqual(page.all('.wp-event-item__name').map((a) => a.textContent), [IMG, IMG]);
});

test('the past flights the network gave are brought in and drawn without it', async (t) => {
  const { start, history, brought, insights } = read();
  let inside = false;
  const page = render(start, {
    insights: async () => (inside ? insights : { ...insights, imported: null }), history: async () => (inside ? brought : history),
    bringIn: async () => { inside = true; return brought; },
  });
  // Also after a failure: a page left standing keeps the run from ending.
  t.after(() => page.unmount());
  await tick();
  const go = async (what, name) => { page.click(page.all(what).find((a) => a.textContent.trim() === name)); await tick(); };
  await go('.wp-nav-rail__item', 'Logbook');
  await go('.wp-tab', 'Insights');
  holds(shown(), '2 sessions');
  page.click(page.button('Bring in my VATSIM history'));
  await tick();
  await tick();
  shown();
  holds(shown(), 'Imported2 sessions');
  assert.deepEqual(page.all('.wp-logbook__row[data-state=imported]').map((r) => r.children[1].textContent.replace(/\s+/g, ' ')), ['No route: no filing', "XEXAfiledto\u2013not in VATSIM's history"]);
  for (const tab of ['Flights', 'You', 'Aircraft', 'Airports']) {
    await go('.wp-tab', tab);
    shown();
  }
});
