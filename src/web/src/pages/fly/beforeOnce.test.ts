// What the last look found on the page before a flight, as rules over all its scenes and the states between them: one press stands there once, a
// sentence is said once, one button is filled, a button that is named is there, and nothing reads the airline again that the core would refuse.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { OPEN_NOTICES } from '../../phrases.ts';
import type { AirlineLists, JumpseatAt, ListsAt } from '../../state.ts';
import { LONGEST, airlineLists, before, beforeViews, jumpsTo, limited, switchedOff, type BeforeView } from '../../testing/beforeViews.ts';
import { openBefore as openPage } from '../../testing/openBefore.ts';
import { close, document } from '../../testing/dom.ts';
import { tick } from '../../testing/line.ts';
import { flyLines } from '../../tips.ts';

after(close);
// A test that fails leaves its page open, and its clocks would keep the run from ending.
const left = new Set<() => void>();
afterEach(() => left.forEach((end) => end()));
async function openBefore(view: BeforeView) {
  const b = await openPage(view), end = () => { left.delete(end); b.end(); };
  left.add(end);
  return { ...b, end };
}
const said = (e: Element) => e.textContent!.trim().replace(/\s+/g, ' ');
/** Every button and link of the stage and of a list that is open over it. The boxes themselves are none. */
const buttons = () => [...document.querySelectorAll<HTMLButtonElement>('.wl-app-shell__stage .wl-button, .wl-popover .wl-button, .wl-bottom-sheet .wl-button')];
const labels = () => buttons().filter((e) => !e.disabled).map(said);
/** These go somewhere else by what they are about, which their words say. */
const BY_WORDS = /^(evt\.|log\.|plg\.|fly\.(jumpseat|signIn|plan\.use|ownRoute|events\.first)$)/;
const press = (e: HTMLElement) => `${e.dataset.press}${BY_WORDS.test(e.dataset.press!) ? ` ${said(e)}` : ''}`;
const twice = (all: string[]) => all.filter((x, i) => all.indexOf(x) !== i);
/** The words of an element itself, without those of its parts. */
const own = (e: Element) => [...e.childNodes].filter((n) => n.nodeType === 3).map((n) => n.textContent).join('').trim().replace(/\s+/g, ' ');
/** The sentences that are seen, one by one. The foot says the same of both airports, the steps under the line are no sentences, and a box with its open list is one control. */
const sentences = () => [...document.querySelectorAll('.wl-app-shell__stage *, .wl-popover *, .wl-bottom-sheet *')]
  // A line under a question is read with its name in front.
  .filter((e) => !e.closest('.wl-app-shell__foot, .wl-step-note__row, .wl-line, .wl-line__steps, .wl-said, .wl-select-box__value, .wl-select-box__group, [role="option"], svg'))
  .flatMap((e) => own(e).split(/(?<=[.?])\s+/)).concat([...document.querySelectorAll('.wl-step-note__row')].map(said)).filter((x) => x.split(' ').length > 2);

const LISTS: ListsAt[] = ['none', 'reading', 'ready', 'signedOut', 'chooseAirline', 'robotCheck', 'unreadable', 'noAnswer', 'noWindow', 'limited', 'notInUse', 'noticesFirst'];
const JUMPS: JumpseatAt[] = ['working', 'signedOut', 'chooseAirline', 'robotCheck', 'reading', 'noAnswer', 'done', 'notDone', 'refused', 'unknown', 'noAirport', 'alreadyThere', 'notOffered', 'several', 'bookingOpen', 'noButton', 'unknownPage', 'notPressed', 'notLoaded', 'notSaved', 'limited', 'noWindow', 'otherAirline', 'openedAnew', 'elsewhere', 'noticesFirst'];
const open = { from: 'XEXA', to: 'XEXB', listName: null, listCode: 'XEXB' }, chosen = { to: 'XEXB', row: { to: 'XEXB', callsign: 'XAMPLE1', departs: '10:03' } }, empty = { flights: [], fleet: null, readAt: null };
const at = (one: ListsAt): Partial<AirlineLists> => ({ at: one, ...(one === 'limited' && limited), ...(one === 'notInUse' && { off: 'Its plugin does not work.' }) });
const views: Record<string, () => BeforeView> = { ...beforeViews };
for (const one of LISTS) for (const [name, more] of Object.entries({ flights: {}, none: empty, booked: { open } })) {
  views[`list ${one}, ${name}`] = () => ({ ...before('vamsysVatsim'), lists: airlineLists({ ...at(one), ...more }), open: 'fly.lists.aircraft' });
  views[`list ${one}, ${name}, aircraft`] = () => ({ ...before('vamsysVatsim', chosen), lists: airlineLists({ ...at(one), fleet: null, ...more }), open: 'fly.pick.craft' });
}
for (const one of LISTS) views[`aircraft ${one}`] = () => ({ ...before('vamsysVatsim', chosen), lists: airlineLists({ fleet: { ...airlineLists().fleet!, at: one, aircraft: [] }, ...(one === 'limited' && { limit: limited.limit, limitSeconds: 600 }) }), open: 'fly.pick.craft' });
for (const one of JUMPS) for (const [name, more] of Object.entries({ ready: {}, limited, unread: { ...empty, from: null, at: 'unreadable' as const }, old: { at: 'noAnswer' as const }, booked: { open }, off: at('notInUse') })) views[`jumpseat ${one}, ${name}`] = () => jumpsTo(one, { says: 'Example words of the airline.' }, more);

/** What breaks a rule, gone through once for all of them. Each view has its box open, where the page has it. */
async function through() {
  const once: string[] = [], reads: string[] = [], stuck: string[] = [], asks = ['signedOut', 'chooseAirline', 'robotCheck'] as (string | undefined)[];
  let named = 0;
  for (const [key, make] of Object.entries(views)) for (const device of key in beforeViews ? [undefined, true] as const : [undefined]) {
    const view = make(), box = view.open, { lists, snapshot } = view, name = `${key}${device ? ', device' : ''}`, b = await openBefore({ ...view, open: undefined, first: undefined, device: view.device ?? device });
    const has = box && b.page.all<HTMLButtonElement>(`.wl-select-box[data-press="${box}"]`)[0];
    if (has && !has.disabled) { b.page.click(has); await tick(); }
    const all = sentences(), there = buttons().map(said), text = all.filter((x) => !Object.values(flyLines).includes(x)).join(' ');
    for (const x of twice(buttons().map(press))) once.push(`${name}: twice the press ${x}`);
    for (const x of twice(all)) once.push(`${name}: twice "${x}"`);
    if (all.filter((x) => /^Reading (?!where)/.test(x)).length > 1) once.push(`${name}: twice that it reads`);
    const filled = buttons().filter((e) => !/wl-button--(quiet|link)/.test(e.className));
    if (filled.length > 1) once.push(`${name}: filled ${filled.map(said).join(', ')}`);
    // What is pressed at the airline or the planner is said to be there.
    for (const [, label] of text.matchAll(/\b[Pp]ress ((?:Read|Check) \w+ again|Check again|Open \w+|Jumpseat to (?:another airport|[A-Z]{4})|[A-Z]\w+)\b(?! (?:once )?there)/g)) {
      named++;
      // Dispatch gives its place to the NOTAMs, and stands there again once they are read.
      if (!there.includes(label) && !(label === 'Dispatch' && there.includes(OPEN_NOTICES))) once.push(`${name}: names ${label}, has ${there.join(', ')}`);
    }

    const jump = snapshot.jumpseat?.at, fleet = snapshot.offer?.kept?.row ? lists!.fleet?.at : undefined;
    const no = lists!.at === 'limited' || lists!.at === 'notInUse' || asks.includes(lists!.at) || asks.includes(fleet) || snapshot.sessions?.vamsys === 'signedOut' || asks.includes(jump) || jump === 'working';
    // One reading under way serves: another press on the flights would do nothing.
    if (lists!.at === 'reading' && b.page.all('.wl-page-before__under [data-press="fly.lists.read"]').length + document.querySelectorAll('.wl-select-box__state [data-press="fly.lists.read"]').length) reads.push(`${name}: while it reads`);
    if (no && labels().some((x) => /^Check (vAMSYS )?again$/.test(x))) reads.push(name);

    const works = lists!.at === 'reading' || ['reading', 'noAnswer'].includes(jump ?? '');
    if (!works && !b.page.all<HTMLButtonElement>('.wl-app-shell__side button, .wl-page-before__under button:not([data-press="evt.open"]), .wl-where-to__field, .wl-page-before__ask button, .wl-select-box[data-press="fly.pick.way"][data-need="true"]').some((e) => !e.disabled)) stuck.push(name);
    b.end();
  }
  return { once, reads, stuck, named };
}
let gone: ReturnType<typeof through> | undefined;
const found = () => (gone ??= through());

test('V1b.3: in every state no press stands there twice, no sentence is said twice, one button at most is filled, and a button that is named is there', async () => {
  const { once, named } = await found();
  assert.equal(once.join('\n'), '');
  assert.ok(named > 10, `${named}`);
});

test('V1a.5: nothing reads the airline again while the core would refuse it, or while the pilot has something to do first', async () => {
  assert.equal((await found()).reads.join('\n'), '');
});

test('V1-R1: in every state something can still be pressed, or wayPoint is at work', async () => {
  assert.equal((await found()).stuck.join('\n'), '');
});

/** What is said and what can be pressed, with one box open. */
async function shows(view: BeforeView) { const b = await openBefore(view), out = { said: sentences().join(' '), can: labels() }; b.end(); return out; }
const readsIn = ({ can }: { can: string[] }) => can.filter((x) => x === 'Check again').length;

test('V1-R1: "Check again" is there again in both boxes once the pilot has signed in or answered, or the time has come', async () => {
  const flights = 'fly.lists.aircraft', craft = 'fly.pick.craft', gone: Partial<AirlineLists> = { ...empty, from: null };
  for (const [is, then] of [['signedOut', 'Sign in'], ['robotCheck', 'Open the window'], ['chooseAirline', 'Open the window']] as const) {
    for (const [box, lists] of [[flights, gone], [craft, { fleet: null }]] as const) {
      const now = await shows({ ...before('vamsysVatsim', chosen), lists: airlineLists({ ...lists, at: is }), open: box });
      assert.deepEqual([now.can.includes(then), readsIn(now)], [true, 0], `${is}, ${box}`);
    }
  }
  assert.equal(readsIn(await shows({ ...before('vamsysVatsim'), lists: airlineLists({ ...gone, at: 'none' }), open: flights })), 1);
  assert.equal(readsIn(await shows({ ...before('vamsysVatsim', chosen), lists: airlineLists({ fleet: null }), open: craft })), 1);
  assert.equal(readsIn(await shows({ ...before('vamsysVatsim'), open: flights })), 1);
  // Over: the core still says "limited", and the time has passed.
  const over = { ...limited, limitSeconds: 0 };
  for (const more of [{ open }, {}]) assert.equal(readsIn(await shows({ ...before('vamsysVatsim'), lists: airlineLists({ ...over, ...more }) })), 1);
  assert.equal(readsIn(await shows({ ...before('vamsysVatsim', chosen), lists: airlineLists({ ...over, fleet: null }), open: craft })), 2, 'the flights and the aircraft');
  // The aircraft say why they are not there, where nothing else does.
  const only = await shows(views['aircraft limited']());
  assert.match(only.said, /Ask again at 10:05Z\./);
});

test('no flight is listed: the page says it, asks for none, and leads to an own route or an airport where there is one', async () => {
  const b = await openBefore(beforeViews.noFlights()), side = () => b.page.all('.wl-page-before__ask :is(.wl-sentence__words, .wl-button)').map(said).join(' ');
  assert.match(side(), /^Example Air has no flight from XEXA\. You can fly your own route with SimBrief\. Fly my own route$/);
  assert.deepEqual([b.page.all('[data-need="true"]').length, b.page.all('[data-press="fly.dispatch"], [data-press="fly.missing"]').length], [0, 0]);
  b.page.click(b.of('fly.ownRoute'));
  await tick();
  assert.deepEqual([b.value('fly.pick.way').startsWith('My own route'), b.value('fly.pick.from')], [true, 'XEXA']);
  b.end();
  // Without the planner nothing leads there, and the way to fly can still be changed.
  const alone = await openBefore({ ...switchedOff(beforeViews.noFlights(), []), snapshot: before('vamsysVatsim', null, {}, { simbrief: 'none' as never }).snapshot });
  assert.equal(alone.page.all('[data-press="fly.ownRoute"]').length, 0);
  assert.ok(!alone.boxOf('fly.pick.way').hasAttribute('disabled'));
  alone.end();
  // Typed, the airport goes with it.
  const typed = await shows({ ...beforeViews.noFlights(), where: 'XEXE' });
  assert.match(typed.said, /Example Air has no flight from XEXA to XEXE\. You can fly it with SimBrief\./);
  // The reminder of the last flight stays in front, and the page still says that there is none.
  const { snapshot } = beforeViews.unsent();
  snapshot.offer!.kept = undefined;
  const last = await shows({ ...beforeViews.noFlights(), snapshot });
  assert.match(last.said, /^The report for XAMPLE9.*Example Air has no flight from XEXA\./);
  assert.ok(last.can.includes('Fly my own route'));
});

test('no flight is listed while the aircraft stands at another airport: it is said once, with the way to an own route', async () => {
  const b = await openBefore(beforeViews.jumpNoFlights());
  assert.equal(said(b.page.find('.wl-app-shell__stage .wl-sentence__words')), 'Example Air has you at XEXD, your aircraft is at XEXA.');
  const line = b.page.all('.wl-page-before__under .wl-page-before__line').find((e) => /has no flight/.test(said(e)))!;
  assert.match(said(line), /^Example Air has no flight from XEX[AD]\. ?Fly my own route$/);
  assert.deepEqual([labels().includes('Jumpseat'), b.page.all('[data-press="fly.dispatch"], [data-press="fly.missing"]').length], [true, 0]);
  b.page.click(b.of('fly.ownRoute'));
  await tick();
  assert.deepEqual([b.value('fly.pick.way').startsWith('My own route'), b.value('fly.pick.from')], [true, 'XEXA']);
  b.end();
  // Without the planner it is still said, and nothing leads there.
  const only = await shows(switchedOff(beforeViews.jumpNoFlights(), ['simbrief']));
  assert.match(only.said, /Example Air has no flight from/);
  assert.ok(!only.can.includes('Fly my own route'));
});

test('the longest name an airline\'s site may have stands whole in the presses, and is left out beside the airline', async () => {
  assert.equal(LONGEST.length, 40);
  const b = await openBefore(beforeViews.jumpLongName());
  assert.ok(labels().includes(`Look at ${LONGEST}`) && labels().includes(`Check ${LONGEST} again`));
  assert.equal(b.value('fly.pick.way'), 'Example Air');
  b.end();
});

test('a last callsign that is still connected: the header does not say the opposite, on any way to fly', async () => {
  for (const way of ['vamsysVatsim', 'vamsysOffline', 'simbriefVatsim', 'justFly'] as const) for (const still of [undefined, 'XAMPLE1']) {
    const view = before(way);
    Object.assign(view.snapshot, { stillConnected: still });
    const b = await openBefore(view), head = b.page.find('.wl-header').textContent!;
    assert.equal(/Not online|Offline/.test(head), !still && way !== 'justFly', `${way}, ${still}: ${head}`);
    b.end();
  }
});

test('a jumpseat the pilot makes in the window has the way to it first, and reading again after it', async () => {
  for (const name of ['jumpSeveral', 'jumpPage', 'jumpNoWindow'] as const) assert.deepEqual((await shows(beforeViews[name]())).can.slice(0, 3).filter((x) => /vAMSYS/.test(x)), ['Look at vAMSYS', 'Check vAMSYS again'], name);
  // At the limit the press that is named stays in sight, and can't be pressed.
  const b = await openBefore(beforeViews.jumpLimit());
  assert.deepEqual(buttons().filter((e) => e.dataset.press === 'fly.lists.read').map((e) => [said(e), e.disabled]), [['Check vAMSYS again', true]]);
  b.end();
});

test('an open booking is asked about before a sign-in, and no other flight is picked beside it', async () => {
  const view = beforeViews.planUnread(), b = await openBefore({ ...view, lists: { ...view.lists!, at: 'signedOut' } });
  assert.deepEqual(b.page.all<HTMLElement>('.wl-select-box').map((e) => e.dataset.press), ['fly.pick.way']);
  assert.ok(labels().includes('Fly this booking') && !labels().includes('Sign in'));
  b.end();
});

test('what can not be done or changes nothing is not offered: a swap of the same airport, a plan without its planner, values of an airline that is off', async () => {
  const same = await shows(beforeViews.same());
  assert.ok(!same.can.includes('Swap From and To') && !/cancelled/.test(same.said), same.said);
  const b = await openBefore(beforeViews.same());
  assert.equal(b.page.all('[data-v="pre.mid"]').length, 0, 'no distance to itself');
  b.end();
  const account = await shows(beforeViews.accountPlan());
  assert.ok(!account.can.includes('Look for my plan') && account.can.includes('Add it in Settings'));
  assert.ok((await shows(before('simbriefVatsim'))).can.includes('Look for my plan'));
  const off = await openBefore(beforeViews.offAirline());
  assert.ok(!/142 passengers/.test(document.body.textContent!) && labels().includes('Go to Plugins'));
  off.end();
});
