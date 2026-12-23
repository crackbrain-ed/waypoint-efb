// K24b, X36: the core's answers to an invented airline, planner and network that give markup in every text they can give, drawn
// by the page. tests/fixtures/example-services/marked.json is what the core said; ExampleServicesTests makes it and holds it to that.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { act, close, render, window } from '../../src/web/src/testing/dom.ts';

after(close);

const read = () => JSON.parse(readFileSync(new URL('../../tests/fixtures/example-services/marked.json', import.meta.url), 'utf8'));
const IMG = '<img src=x onerror=alert(1)>', BOLD = '<b onclick=x>y</b>';
const tick = () => act(async () => {});

/** What the page shows now, once it is sure that no text of a service became a part of the page. */
function shown() {
  const { body } = window.document;
  assert.deepEqual([...body.querySelectorAll('[onerror], [onclick], [src="x"]')].map((e) => e.outerHTML), []);
  return body.textContent.replace(/\s+/g, ' ');
}

const holds = (text, ...parts) => { for (const part of parts) assert.ok(text.includes(part), `${part}\nis not in\n${text}`); };

/** One moment of the flight, and what is to be read in it. */
const moments = {
  state90: [`Alternate filed ${BOLD.replaceAll('>', '\u203a')}, plan ${IMG}`, `plan XAAAB ${IMG} XAAAC`, `Alternate ${IMG}.`, `Tower${BOLD}`],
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
  // The airline's card, until the page draws a way to fly that it does not know.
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
