// K24b, X36: the core's answers to an invented airline, planner and network that give markup in every text they can give, drawn
// by the page. tests/fixtures/example-services/marked.json is what the core said; ExampleServicesTests makes it and holds it to that.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { close, window } from '../../src/web/src/testing/dom.ts';
import { openLine } from '../../src/web/src/testing/line.ts';
import { settle } from '../../src/web/src/testing/logbook.ts';

after(close);

const read = () => JSON.parse(readFileSync(new URL('../../tests/fixtures/example-services/marked.json', import.meta.url), 'utf8'));
const IMG = '<img src=x onerror=alert(1)>', BOLD = '<b onclick=x>y</b>', LOST = '<i onclick=x';
const FILED = BOLD.replaceAll('>', '\u203a');
const { document } = window;
/** The page with the catalogue that names the invented services. */
async function open(t, snapshot, { gets = {}, ...options } = {}) {
  window.history.replaceState(null, '', '/');
  const line = await openLine(snapshot, { gets: { '/api/plugins': () => read().catalogue, ...gets }, ...options }), { page } = line;
  // Also after a failure: a page left standing keeps the run from ending.
  t.after(line.end);
  await settle();
  const press = async (what, name = '') => {
    const target = () => [...document.querySelectorAll(what)].find((e) => (e.getAttribute('aria-label') ?? e.textContent).includes(name));
    await until(target);
    page.click(target() ?? assert.fail(what + ' ' + name + ' is not in ' + document.body.textContent));
    await settle();
  };
  return { ...line, press };
}
/** The code of a page or of a part of it comes when it is first shown. */
const until = async (there) => { for (const end = Date.now() + 20_000; !there() && Date.now() < end;) await settle(); };

/** What the page shows now, once it is sure that no text of a service became a part of the page. */
function shown() {
  const { body } = document;
  assert.deepEqual([...body.querySelectorAll('[onerror], [onclick], [src="x"]')].map((e) => e.outerHTML), []);
  const text = body.textContent.replace(/\s+/g, ' ');
  // What stood where only a code can: nowhere, also not in what a picture or a button is called.
  assert.ok(!body.innerHTML.toLowerCase().includes(LOST) && !text.toLowerCase().includes(LOST), text);
  return text;
}

const holds = async (...parts) => {
  await until(() => parts.every((part) => shown().includes(part)));
  const text = shown();
  for (const part of parts) assert.ok(text.includes(part), part + '\nis not in\n' + text);
};

/** One moment of the flight, what is opened there by the start of its name, and what is to be read in it. */
const moments = {
  state90: [[null, 'XEXA Tower ' + BOLD], ['.wl-app-shell [data-press="wx.more"]', 'Alternate ' + IMG + '.']],
  state900: [['[data-press="more.value"]', IMG + '12 NM']],
  state2540: [['[data-press="more.value"]', 'Alternate' + IMG]],
  state3590: [[null, 'The flight is saved.']],
};
for (const [name, looks] of Object.entries(moments)) {
  test('the flight at ' + name + " shows a service's markup as it was typed", async (t) => {
    const { press } = await open(t, read()[name]);
    for (const [what, text] of looks) {
      if (what) await press(what);
      await holds(text);
    }
    // Every other list of the page too: none makes a part of the page of it.
    for (let i = 0; i < document.querySelectorAll('[aria-expanded="false"]').length; i++) {
      document.querySelectorAll('[aria-expanded="false"]')[i].click();
      await settle();
      shown();
    }
  });
}

test('what was filed otherwise than planned stands beside the plan as it was typed', async (t) => {
  const { state90 } = read();
  // The invented way of flying has no stop for the filing: this one has.
  state90.flight.start.scenario = 'vamsysVatsim';
  const { press } = await open(t, state90), upper = FILED.toUpperCase();
  await holds('Filed ' + upper + '. The plan says XEXA.', 'Filed ' + upper + '. The plan says XEXB.', 'Filed ' + FILED + '. The plan says ' + IMG + '.', 'Filed ' + upper.split('/')[0] + '. The plan says XTWN.', 'The plan says XAAAB ' + IMG + ' XAAAC.');
  await press('[data-press="more.stop"]', 'Plan');
  await holds('departure filed ' + upper + ', plan XEXA', 'First waypoint' + IMG);
});

test('the debrief is drawn without it', async (t) => {
  const { start, debrief, insights, brought } = read();
  const { press } = await open(t, start, { insights: async () => insights, history: async () => brought, debrief: async () => debrief });
  await press('nav button', 'Logbook');
  await press('[role="tab"]', 'Flights');
  await until(() => document.querySelector('[data-press="log.open"]'));
  shown();
  await press('[role="tab"]', 'Insights');
  await press('[data-press="ins.last.open"]');
  await until(() => document.querySelector('[data-v^="deb."]'));
  assert.ok(document.querySelector('[data-v^="deb."]'));
  await holds('WPT101', 'First landing at XEXB');
  await press('nav button', 'Fly');
});

test("the airline's flights and aircraft and both lists of events show it as it was typed", async (t) => {
  const { start, lists, events } = read();
  // The page draws the ways it knows itself: the invented one has no form.
  start.setup.featured = 'vamsysVatsim';
  start.offer.from = { icao: 'XEXA', source: 'sim' };
  const answered = async () => lists;
  const { press, sent } = await open(t, start, { gets: { '/api/airline/lists': () => lists, '/api/events': () => events }, lists: { view: answered, events: async () => events } });
  await press('.wl-select-box[data-press="fly.lists.aircraft"]');
  await holds(IMG + ' XEXA to XEXB, XTWN ' + IMG);
  await press('[role="option"]', IMG);
  const asked = sent.find((s) => s.url === '/api/airline/aircraft');
  assert.equal(asked.body.callsign, IMG);
  await asked.answer(lists);
  await settle();
  await press('.wl-select-box[data-press="fly.pick.craft"]');
  await holds('X-EXMP', 'The aircraft your airline allows on ' + IMG + '.');
  assert.ok([...document.querySelectorAll('[role="option"]')].some((o) => o.textContent.includes(IMG)));
  await press('[data-press="evt.open"]');
  await holds('All events');
  for (const list of ['evt.airline', 'evt.network']) assert.ok(document.querySelector('[data-v="' + list + '"]').textContent.includes(IMG), list);
});

test('the past flights the network gave are brought in and drawn without it', async (t) => {
  const { start, history, brought, insights } = read();
  let inside = false;
  const { press, sent } = await open(t, start, { insights: async () => (inside ? insights : { ...insights, imported: null }), history: async () => (inside ? brought : history) });
  await press('nav button', 'Logbook');
  await press('[role="tab"]', 'Flights');
  await holds('VATSIM publishes your past sessions.');
  await press('[data-press="hist.bring"]');
  const asked = sent.find((s) => s.url === '/api/history/bring-in');
  assert.deepEqual(asked.body, { preview: 'a stamp' });
  inside = true;
  await asked.answer(brought);
  await settle();
  await holds('No route: no flight plan', 'From XEXA, filed');
  for (const [tab, text] of [['Insights', 'Last flight'], ['You', 'imported from VATSIM'], ['Aircraft', 'X-EXMP'], ['Airports', '1 session filed, imported from VATSIM'], ['Evenings', 'plan ' + IMG]]) {
    await press('[role="tab"]', tab);
    await holds(text);
  }
});

test('planted: the same text put in as markup, or where only a code stands, is seen', async (t) => {
  await open(t, read().state90);
  const place = document.body.appendChild(document.createElement('p'));
  for (const [text, seen] of [[IMG, /onerror/], [BOLD, /onclick/], ['<i onclick=x>y</i>', /onclick/]]) {
    place.innerHTML = text;
    assert.throws(shown, seen, text);
  }
  place.textContent = LOST;
  assert.throws(shown, /onclick/);
  place.textContent = IMG + BOLD;
  assert.ok(shown().includes(IMG + BOLD));
  place.remove();
});
