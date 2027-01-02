// The page of a debrief under jsdom: what it says, what its presses send, and what a stored flight does not have.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, close, document, media, pageTools, source, window, type Page } from '../../testing/dom.ts';
import { openDebrief } from '../../testing/debrief.ts';
import { debriefViews, unreadViews, whole } from '../../testing/debriefViews.ts';
import { openLine, tick, until } from '../../testing/line.ts';
import { openLogbook, settle } from '../../testing/logbook.ts';
import { historyAt, twenty } from '../../testing/logbookViews.ts';
import { wholeCatalogue } from '../../testing/plugins.ts';
import { load, loadDebrief } from '../../testing/snapshots.ts';

after(close);
const press = (page: Page, id: string) => page.all(`[data-press="${id}"]`);
const say = (page: Page) => page.find('[data-v="deb.say"] .wl-sentence').textContent!;
const key = (target: Element, name: string) => act(() => { target.dispatchEvent(new window.KeyboardEvent('keydown', { key: name, bubbles: true })); });
const refuse = (message: string, code: string) => ({ error: { message, code } });

test('risk 7: every value of the debrief stands on the page', async () => {
  const { page, end } = await openDebrief(debriefViews.done());
  for (const id of ['land', 'stable', 'air', 'block', 'report', 'say', 'scores', 'touch', 'approach', 'path', 'table', 'real', 'times', 'fuel', 'evening']) assert.ok(page.all(`[data-v="deb.${id}"]`).length > 0, id);
  assert.equal(page.all('.wl-debrief-bar').length, 0);
  assert.equal(page.all('.wl-button[data-kind="filled"]').length <= 1, true);
  end();
  const first = await openDebrief(debriefViews.first());
  assert.ok(first.page.all('[data-v="deb.first"]').length > 0);
  first.end();
});

test('the flight is finished without its report by the one link under what is asked', async () => {
  const { page, sent, end } = await openDebrief(debriefViews['your turn']());
  const finish = press(page, 'deb.done')[0];
  assert.equal(finish.textContent, 'Finish without it');
  page.click(finish);
  await tick();
  assert.deepEqual(sent.map((s) => s.body), [{ without: true }]);
  end();
});

test('a refusal is said over what is asked, which keeps its presses', async () => {
  const { page, sent, end } = await openDebrief(debriefViews['your turn']());
  page.click(press(page, 'deb.done')[0]);
  await tick();
  await sent[0].answer(refuse('No room on the disk.', 'disk'), 409);
  assert.match(say(page), /No room on the disk\./);
  assert.deepEqual(['fly.openTracker', 'dis.done', 'deb.done'].map((id) => press(page, id).length), [1, 1, 1]);
  end();
});

test('risk 5: "Stop" is on the page while it counts, and carries the round', async () => {
  const { page, sent, end } = await openDebrief(debriefViews.counting());
  assert.equal(press(page, 'deb.leave').length, 1);
  page.click(press(page, 'deb.leave')[0]);
  await tick();
  assert.equal(sent.length, 1);
  assert.match(JSON.stringify([sent[0].url, sent[0].body]), /leave.*"round":\d+/);
  end();
  const next = await openDebrief(debriefViews.disconnecting());
  next.page.click(press(next.page, 'dis.stop')[0]);
  await tick();
  assert.match(JSON.stringify(next.sent.map((s) => s.body)), /"round":3/);
  next.end();
});

test('risk 4: "Fly on from here" tells the core whether it may disconnect', async () => {
  for (const off of [false, true]) {
    const view = debriefViews.done();
    if (off) view.told.flight!.disconnectsOnNext = true;
    const { page, sent, end } = await openDebrief(view);
    assert.equal(/also disconnects XAMPLE1 from VATSIM/.test(say(page)), off);
    page.click(press(page, 'deb.flyOn')[0]);
    await tick();
    assert.match(JSON.stringify(sent[0].body), new RegExp(`"disconnect":${off}`));
    end();
  }
});

test('risk 6: a stored flight has nothing that sends or ends anything; Back returns to where it was opened', async () => {
  const { page, sent, end } = await openDebrief(debriefViews.stored());
  for (const id of ['deb.done', 'deb.flyOn', 'deb.reportSend', 'deb.leave', 'dis.stop', 'dis.done', 'dis.skip', 'fly.openTracker']) assert.equal(press(page, id).length, 0, id);
  assert.equal(page.find('.wl-nav-rail__place[aria-current]').textContent, 'Logbook');
  page.click(press(page, 'deb.back')[0]);
  await settle(); await settle();
  assert.ok(press(page, 'ins.last.open').length > 0);
  assert.equal(sent.length, 0);
  end();
});

test('risk 7: a note is muted from its menu, and the message says where it comes back', async () => {
  let reads = 0;
  const view = debriefViews.done(), { page, sent, end } = await openDebrief(view, { debrief: async () => { reads++; return whole(); } });
  page.click(press(page, 'deb.muteMenu')[0]);
  const [month, good] = [...document.querySelectorAll('[data-press="deb.mute"]')];
  assert.deepEqual([month.textContent, good.textContent], ['Mute for 30 days', 'Mute for good']);
  page.click(good);
  await tick();
  assert.match(JSON.stringify(sent[0].body), /"forGood":true/);
  const before = reads;
  await sent[0].answer({});
  await settle();
  assert.match(document.body.textContent!, /For good\. Switch them on again under You\./);
  assert.equal(reads, before + 1, 'the notes are read again');
  end();
});

test('the reading of the profile goes in steps and leaves with Escape', async () => {
  const { page, end } = await openDebrief(debriefViews.done()), chart = press(page, 'deb.read')[0];
  const now = () => chart.getAttribute('aria-valuetext');
  const none = now();
  key(chart, 'ArrowRight');
  assert.notEqual(now(), none);
  key(chart, 'Escape');
  assert.equal(now(), none);
  end();
});

test('a recording that can\'t be read says why, and the flight can still be closed', async () => {
  const { page, end } = await openDebrief(debriefViews.done(), { debrief: () => Promise.reject(new Error('No answer.')) });
  await settle();
  assert.match(say(page), /The debrief was not read\..*No answer\./);
  assert.equal(press(page, 'deb.flyOn').length, 1);
  end();
});

test('risk 3: "Check again" asks for the debrief again, on the page of the flight and from a list', async () => {
  const listed = Object.values(debriefViews).map((of) => of()).find((v) => !v.own)!;
  for (const view of [debriefViews.done(), listed]) {
    let reads = 0;
    const load = () => (reads++, fails ? Promise.reject(new Error('No answer.')) : Promise.resolve(structuredClone(view.debrief!)));
    let fails = true;
    const { page, end } = view.own ? await openDebrief(view, { debrief: load }) : await openLogbook({ told: view.told, insights: twenty({}), history: historyAt() }, 'Insights', { debrief: load });
    if (!view.own) { page.click(page.find('[data-press="ins.last.open"]')); await until(() => press(page, 'deb.again').length); }
    await settle();
    const [before, [again]] = [reads, press(page, 'deb.again')];
    assert.equal(again.textContent, 'Check again');
    fails = false;
    page.click(again);
    await settle();
    assert.equal(reads, before + 1);
    assert.equal(press(page, 'deb.again').length, 0);
    assert.doesNotMatch(document.body.textContent!, /The debrief was not read/);
    end();
  }
});

test('risk 2: nothing recorded is told as that, and never as 0', async () => {
  const { page, end } = await openDebrief({ ...debriefViews.unrecorded(), debrief: loadDebrief('cant-tell') });
  assert.match(say(page), /^The landing was not recorded\./);
  assert.match(page.find('[data-v="deb.touch"]').textContent!, /Not recorded/);
  for (const figure of page.all('.wl-value__figure, .wl-lead-value__figure')) assert.doesNotMatch(figure.textContent!, /^0(\s|$)/);
  end();
});

test('a flight that was stopped has no score, and one stopped in flight has no touchdown to tell of', async () => {
  for (const [kind, scores, touch] of [['returned', true, true], ['stoppedAfterLanding', false, true], ['stoppedInFlight', false, false]] as const) {
    const debrief = { ...loadDebrief('scored'), ended: { kind, airport: null }, ...(!scores && { landing: null, flight: null, notes: [] }) } as never;
    const { page, end } = await openDebrief({ ...debriefViews.stored(), debrief });
    assert.deepEqual([/of 100/.test(page.text()), !!page.all('[data-v="deb.touch"]').length, !!page.all('[data-v="deb.approach"]').length], [scores, touch, touch], kind);
    end();
  }
});

test('risk 8: with a catalogue without a tracker no sentence of the page names one', async () => {
  const { page, end } = await openDebrief(debriefViews['your turn']()), text = () => press(page, 'fly.openTracker')[0].textContent;
  assert.equal(text(), 'Open Pegasus');
  try {
    act(() => pageTools.learn(null));
    assert.equal(text(), 'Open the tracker');
  } finally { act(() => pageTools.learn(wholeCatalogue())); }
  end();
});

test("the pilot's own word stands in the list of the report; on a phone it asks once more", async () => {
  for (const phone of [false, true]) {
    media.phone = phone;
    const { page, sent, end } = await openDebrief(debriefViews['your turn']()), skip = () => [...document.querySelectorAll<HTMLElement>('[data-press="dis.skip"]')][0];
    page.click(page.find('[data-press="more.value"][data-v="deb.report"]'));
    page.click(skip());
    await tick();
    assert.equal(sent.length, phone ? 0 : 1);
    if (phone) {
      assert.match(document.body.textContent!, /It can't be taken back\./);
      page.click(skip());
      await tick();
    }
    assert.match(sent[0].url, /completePegasus.*skip/);
    end();
  }
  media.phone = false;
});

/** Every press of the page in its place: at the right edge, in a row of a countdown, or under the words. */
const placed = (page: Page) => page.all('.wl-app-shell__top [data-press]').filter((b) => !b.closest('.wl-app-shell__values') && b.tagName === 'BUTTON').map((b) => [b.getAttribute('data-press'), b.closest('.wl-app-shell__side') ? 'edge' : b.closest('.wl-app-shell__ask') && !b.closest('.wl-step-note') ? 'row' : b.closest('[data-v="deb.say"]') && (media.phone || !b.closest('.wl-step-note__presses')) ? 'under' : 'beside']);
test('on a PC and on a phone every press of a state stands once, under its words or in the row of its countdown, and alone at the edge what is for the whole flight', async () => {
  for (const phone of [false, true]) for (const [name, make] of Object.entries({ ...debriefViews, ...unreadViews })) {
    const view = make();
    if (!view.own) continue;
    media.phone = phone;
    const { page, end } = await openDebrief(view), all = placed(page), ids = all.map(([id]) => id);
    end();
    assert.equal(new Set(ids).size, ids.length, `${name}, phone ${phone}: ${ids}`);
    for (const [id, place] of all) assert.equal(place, id === 'deb.flyOn' ? 'edge' : id === 'deb.leave' || id === 'dis.stop' ? 'row' : 'under', `${name}, phone ${phone}: ${id}`);
  }
  media.phone = false;
});

test('risk 6: a recent flight on the page before a flight opens the same page, and Back returns there', async () => {
  const { page, sent, end } = await openLine(load('start-recent'), { debrief: async () => whole() });
  page.click(page.button('Fly'));
  await settle();
  page.click(press(page, 'log.open')[0]);
  await until(() => press(page, 'deb.back').length);
  for (const id of ['deb.done', 'deb.flyOn', 'deb.reportSend', 'deb.leave', 'dis.stop']) assert.equal(press(page, id).length, 0, id);
  page.click(press(page, 'deb.back')[0]);
  await settle();
  assert.ok(press(page, 'log.open').length > 0);
  assert.equal(sent.length, 0);
  end();
});

const { HELD } = await source('/src/stage/debrief/held.ts') as typeof import('../../stage/debrief/held.ts');
/** What only the flight just ended has. */
const OWN = ['deb.flyOn'];
test('the flight that has just ended is the own one also after a restart: the question stands there with its presses', async () => {
  const view = debriefViews['your turn']();
  view.told.flight!.report = { canSend: true, mayBeSent: false, afterRestart: true };
  const { page, sent, end } = await openLine(view.told, { debrief: async () => whole() });
  await until(() => page.all('[data-v="deb.say"]').length);
  assert.match(say(page), /^The Pegasus report for XAMPLE1 is not sent yet\./);
  assert.deepEqual([press(page, 'deb.back').length, press(page, 'deb.reportSend').length, press(page, 'deb.done').length], [0, 1, 1]);
  assert.equal(page.find('.wl-nav-rail__place[aria-current]').textContent, 'Fly');
  page.click(press(page, 'deb.reportSend')[0]);
  await tick();
  assert.equal(sent.length, 1);
  await sent[0].answer(view.told);
  const all = () => ['deb.reportSend', 'fly.openTracker', 'dis.done', 'deb.done', 'deb.leave'].map((id) => press(page, id).length), after = (s: Snapshot) => { s.flight!.report!.afterRestart = true; page.update(s); return all(); };
  // From here on the page follows the core alone: it waits, counts, has pressed, and ended without the report.
  assert.deepEqual(after(debriefViews.held().told), [0, 1, 1, 1, 0]);
  assert.deepEqual(after(debriefViews.counting().told), [0, 0, 0, 0, 1]);
  assert.deepEqual(after(debriefViews.pressed().told), [0, 0, 0, 0, 0]);
  await act(async () => { await new Promise((ok) => setTimeout(ok, HELD + 100)); });
  assert.deepEqual(after(debriefViews['your turn']().told), [0, 1, 1, 1, 0]);
  end();
});

test('a Windows notification opens the flight just ended with its presses, and an older one without', async () => {
  const on: ((e: { data: unknown }) => void)[] = [], before = Object.getOwnPropertyDescriptor(globalThis, 'chrome');
  Object.assign(globalThis, { chrome: { webview: { addEventListener: (_: string, f: (e: { data: unknown }) => void) => { on.push(f); }, removeEventListener: () => {} } } });
  try {
    const view = debriefViews.counting(), { page, end } = await openLine(view.told, { debrief: async () => whole() });
    const told = async (id: string) => { act(() => { for (const f of on) f({ data: { open: 'debrief', id } }); }); for (let i = 0; i < 5; i++) await settle(); };
    await told(view.told.flight!.id);
    assert.equal(press(page, 'deb.back').length, 0);
    for (const id of [...OWN, 'deb.leave']) assert.equal(press(page, id).length, 1, id);
    assert.equal(page.all('.wl-banner [data-press="deb.leave"]').length, 0, 'the countdown stands once, at the flight');
    await told('an-older-one');
    assert.equal(press(page, 'deb.back').length, 1);
    for (const id of OWN) assert.equal(press(page, id).length, 0, id);
    end();
  } finally { if (before) Object.defineProperty(globalThis, 'chrome', before); else delete (globalThis as { chrome?: unknown }).chrome; }
});

test('risk 5: two countdowns at once stand with a press each, and each sends its own', async () => {
  for (const [id, path, round] of [['deb.leave', /leave/, /"round":\d+/], ['dis.stop', /vpilot\/stop$/, /"round":3/]] as const) {
    const { page, sent, end } = await openDebrief(debriefViews.both());
    assert.equal(page.all('.wl-app-shell__ask').length, 2);
    const own = press(page, id);
    assert.equal(own.length, 1, id);
    page.click(own[0]);
    await tick();
    assert.match(sent[0].url, path);
    assert.match(JSON.stringify(sent[0].body), round);
    end();
  }
});

/** What stands in the rows, in their order: the press, or "-" where only its place is kept. */
const places = (page: Page) => page.all('.wl-app-shell__ask').map((row) => [...row.querySelectorAll('.wl-button')].map((b) => (b.tagName === 'BUTTON' ? b.getAttribute('data-press') : '-')).join(' '));
test('a countdown that ends leaves the place of its press empty for a moment, so that a late press meets nothing', async () => {
  for (const [name, after, row] of [['counting', 'done', ['-']], ['disconnecting', 'done', ['-']], ['counting', 'pressed', ['-']], ['counting', 'your turn', ['-']], ['counting', 'disconnecting', ['-']], ['both', 'counting', ['deb.leave', '-']], ['both', 'disconnecting', ['-', 'dis.stop']], ['both', 'done', ['-', '-']]] as const) {
    const { page, sent, end } = await openDebrief(debriefViews[name]()), from = `${name} to ${after}`, was = page.all('.wl-app-shell__ask').length;
    page.update(debriefViews[after]().told);
    assert.deepEqual(places(page), row, from);
    // The words that stood there hold the height of the row, and are not read again. What the page says now stands with them.
    assert.equal(page.all('.wl-page-around__held-was[aria-hidden="true"]').length, row.filter((r) => r === '-').length, from);
    assert.ok(was <= page.all('.wl-app-shell__ask').length, from);
    // The next flight stays at the edge: it never comes where the press stood.
    assert.deepEqual(placed(page).filter(([, place]) => place !== 'row'), [['deb.flyOn', 'edge']], from);
    for (const gone of page.all('[data-gone]')) page.click(gone);
    await tick();
    assert.equal(sent.length, 0, from);
    // A new second of the flight changes nothing of it.
    page.update(debriefViews[after]().told);
    assert.deepEqual(places(page), row, from);
    await act(async () => { await new Promise((ok) => setTimeout(ok, HELD + 100)); });
    // Then the page stands as always, with the press of the next countdown in the place. Only over one that still counts the place stays.
    const over = from === 'both to disconnecting';
    assert.equal(page.all('[data-gone]').length, over ? 1 : 0, from);
    assert.equal(press(page, 'dis.stop').length, after === 'disconnecting' ? 1 : 0, from);
    page.update(debriefViews.done().told);
    if (over) assert.deepEqual(places(page), ['-', '-'], from);
    end();
  }
});
test('the presses of a report whose countdown ended come back after the moment, under the disconnect that still counts', async () => {
  const both = debriefViews.both(), { page, end } = await openDebrief(both), now = debriefViews.held().told;
  now.flight!.asks!.push(both.told.flight!.asks!.find((a) => a.id === 'disconnect')!);
  page.update(now);
  assert.deepEqual(places(page), ['-', 'dis.stop']);
  await act(async () => { await new Promise((ok) => setTimeout(ok, HELD + 100)); });
  page.update(now);
  assert.deepEqual(places(page), ['-', 'dis.stop', 'fly.openTracker dis.done deb.done']);
  end();
});
/** The rows of the page with their presses, by what each says. */
const stood = (page: Page) => page.all('.wl-app-shell__said > *').map((row) => [row.textContent!.replace(/\d+ s\./, '# s.'), ...[...row.querySelectorAll('[data-press]')].map((b) => b.getAttribute('data-press'))]);
test('nothing of a report that waits moves when the countdown of the disconnect beside it begins and ends', async () => {
  for (const view of ['held', 'your turn'] as const) for (const afterRestart of [false, true]) {
    const before = debriefViews[view](), told = before.told;
    told.flight!.report!.afterRestart = afterRestart;
    const during = structuredClone(told), both = debriefViews.both().told;
    during.flight!.asks!.push(both.flight!.asks!.find((a) => a.id === 'disconnect')!);
    const { page, end } = await openDebrief(before), at = `${view}, ${afterRestart}`, was = stood(page);
    assert.ok(was.flat().includes('fly.openTracker'), at);
    const same = (now: ReturnType<typeof stood>) => assert.deepEqual(now.slice(0, was.length), was, at);
    page.update(during);
    same(stood(page));
    assert.deepEqual([stood(page).length, stood(page).at(-1)!.at(-1)], [was.length + 1, 'dis.stop'], at);
    page.update(told);
    same(stood(page));
    await act(async () => { await new Promise((ok) => setTimeout(ok, HELD + 100)); });
    assert.deepEqual(stood(page), was, at);
    end();
  }
});
test('the next round of a countdown keeps the place empty as well, and what is held goes when its time is over', async () => {
  const { slotsOf, freeAt } = await source('/src/stage/debrief/held.ts') as typeof import('../../stage/debrief/held.ts');
  const count = (round: number) => ({ key: 'report' as const, sentence: { text: 'x' } as never, presses: [{ label: 'Stop', press: 'deb.leave', args: { round }, icon: null, kind: 'quiet' as const }] }), one = count(1), two = count(2);
  const first = slotsOf(null, [one], 0), next = slotsOf(first, [two], 5000);
  assert.deepEqual([first?.map((r) => !!r.gone), next?.map((r) => !!r.gone), freeAt(first, 0), freeAt(next, 5000)], [[false], [true], null, 5000 + HELD]);
  assert.deepEqual(slotsOf(next, [two], 5000 + HELD)?.map((r) => !!r.gone), [false]);
  assert.equal(slotsOf(slotsOf(next, [], 6000), [], 6000 + HELD), null);
  assert.equal(slotsOf(null, [{ ...one, presses: [] }], 0), null, 'without a countdown the page keeps no place');
});

test('a time away lies on the line of the debrief', async () => {
  const { page, end } = await openDebrief(debriefViews.stored());
  assert.equal(page.all('.wl-app-shell__line .wl-line__path--away').length, 1);
  end();
});

const { airportNames } = await source('/src/airports.ts') as typeof import('../../airports.ts');
const ends = (page: Page) => page.all('[data-v="deb.path"] .wl-profile-chart__names span').map((e) => e.textContent);
/** A flight between two airports nobody has asked for yet. */
const between = (from: string, to: string) => { const told = debriefViews.done(); told.debrief = { ...told.debrief!, start: { ...told.debrief!.start!, from, to } }; return told; };
const known = (icao: string, city: string | null, name: string | null = null) => act(() => airportNames.put({ icao, iata: null, name, city, country: null }));

test('kept 2: without a name the code stands alone, and a name that comes late appears under it', async () => {
  const { page, end } = await openDebrief(between('XQAA', 'XQAB'));
  assert.deepEqual(page.all('[data-v="deb.path"] .wl-profile-chart__foot span').map((e) => e.textContent).filter((t) => /^XQA/.test(t!)), ['XQAA', 'XQAB']);
  assert.deepEqual(ends(page), []);
  known('XQAB', 'Example Ridge');
  assert.deepEqual(ends(page), ['', 'Example Ridge'], 'it stands at its own end');
  known('XQAA', 'Example Bay', 'Example Bay International');
  assert.deepEqual(ends(page), ['Example Bay International', 'Example Ridge']);
  end();
});

test('kept 2: a name with markup is text', async () => {
  const bad = '<img src=x onerror=alert(1)>', { page, end } = await openDebrief(between('XQAC', 'XQAD'));
  known('XQAC', bad);
  assert.deepEqual(ends(page), [bad, '']);
  assert.equal(page.all('[data-v="deb.path"] img').length, 0);
  end();
});

test('a press on a stop brings the line closer to it and opens its list, once; closing the list goes back, with the focus on the stop', async () => {
  for (const view of [debriefViews.done(), debriefViews.stored()]) {
    const { page, sent, end } = await openDebrief(view), stops = () => page.all('.wl-line__press').map((e) => e.dataset.stop), all = stops(), landing = () => page.find('[data-stop="ld"]'), lists = () => document.querySelectorAll('.wl-popover').length;
    assert.ok(all.includes('gateOut') && page.all('[data-press="line.whole"]').length === 0);
    for (const close of [() => key(document.activeElement!, 'Escape'), () => page.click(document.querySelector<HTMLElement>('.wl-scrim')!)]) {
      page.click(landing());
      await tick();
      assert.deepEqual([lists(), landing().getAttribute('aria-expanded'), stops().includes('gateOut'), stops().includes('ld')], [1, 'true', false, true]);
      close();
      await tick();
      assert.deepEqual([lists(), stops()], [0, all]);
      assert.ok(document.activeElement === landing());
    }
    assert.deepEqual(sent, []);
    end();
  }
});

test('a stored flight whose report is open says so, with the presses for that flight alone', async () => {
  const stored = debriefViews.stored(), id = stored.debrief!.id, open = (flight: string) => ({ ...stored, told: { ...stored.told, unsentReport: 'XAMPLE1', unsentReportFlight: flight, unsentReportTracker: 'pegasus' } });
  const { page, sent, end } = await openDebrief(open(id));
  assert.match(page.text('[data-v="deb.say"]'), /^The report for XAMPLE1 was not seen as sent\./);
  assert.deepEqual(['fly.openTracker', 'fly.reportSent', 'fly.withoutReport', 'deb.back'].map((p) => press(page, p).length), [1, 1, 1, 1]);
  page.click(press(page, 'fly.reportSent')[0]);
  await settle();
  assert.deepEqual(sent.map((x) => x.url), [`/api/flights/${id}/report/sent`]);
  end();
  const other = await openDebrief(open('another'));
  assert.equal(press(other.page, 'fly.reportSent').length, 0);
  other.end();
});
