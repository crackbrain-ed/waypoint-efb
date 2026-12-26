// Several questions at once: a press never stands without the sentence it answers, and none of the page before is missing or only in More.
import assert from 'node:assert/strict';
import { after, afterEach, test } from 'node:test';
import { isStartAsk, onStandAsks } from '../../asks.ts';
import { askRows } from '../../stage/asks.ts';
import type { PlanAsk, Snapshot } from '../../state.ts';
import { close, document, media } from '../../testing/dom.ts';
import { dispatchViews } from '../../testing/dispatchViews.ts';
import { load, openLine, tick } from '../../testing/aroundViews.ts';

after(close);
afterEach(() => { media.phone = false; });

const checks = { tonights: { id: 'tonights', state: 'differs', note: 'plan to XEXD, you typed XEXB', distanceNm: null }, filing: { id: 'filing', state: 'differs', note: 'level filed FL240, plan FL250', distanceNm: null },
  atOrigin: { id: 'atOrigin', state: 'differs', note: '148 nm from XEXA', distanceNm: 148 } } as const;
const countdowns = { none: [], tracker: ['tracker'], client: ['client'], both: ['tracker', 'client'] } as const;
/** The flight with this ask, this countdown and this difference at once. */
function at(id: PlanAsk['id'], count: keyof typeof countdowns, differs: keyof typeof checks | 'none'): Snapshot {
  const s = load('vatsim-differs'); if (id === 'jumpseat') s.flight!.start = { ...load('vamsys-jumpseat').flight!.start!, scenario: 'vamsysVatsim' };
  const flight = s.flight!, model = flight.asks!.find((a) => a.state === 'current')!, on: readonly string[] = countdowns[count];
  const ask = (x: PlanAsk['id'], more: Partial<PlanAsk> = {}): PlanAsk => ({ ...model, id: x, state: 'current', title: `Title of ${x}`, line: `Words of ${x}.`, said: true, ...more });
  const client = ask(id === 'disconnect' ? id : 'connect', { countdown: { round: 4, secondsLeft: 6 } });
  flight.asks = on.includes('client') ? [client, ...(id === client.id ? [] : [ask(id, { state: 'waiting' })])] : [ask(id)];
  flight.checks = differs === 'none' ? [] : [checks[differs]] as unknown as typeof flight.checks;
  if (on.includes('tracker')) s.pegasus = { flightId: flight.id, step: 'refresh', round: 3, secondsLeft: 8 } as Snapshot['pegasus'];
  return s;
}

const all = (host: ParentNode, selector: string) => [...host.querySelectorAll<HTMLElement>(selector)];
const label = (b: HTMLElement) => b.textContent!.trim();
/** The page before said some of them in other words. */
const same: Record<string, string> = { 'Read the plan again': 'Read plan again' };
const sorted = (words: string[]) => words.map((w) => same[w] ?? w).sort();
const plain = (text: string) => text.replace(/\s+/g, ' ');

/** What the page before the new one offered, by the question it answers: read from it while it was there, ask by ask. */
const offered = {
  tracker: ['Leave it to me'], differs: { tonights: ["Use the plan's airport", 'Read plan again'], filing: ['Check again'], atOrigin: [] },
  asked: { makePlan: ["I've generated it", 'Open SimBrief', 'Skip the plan'], submitFiling: ['File it myself', 'Skip filing'], startRest: ['It runs already', 'Not this time'], refreshPegasus: ['Not this time', 'Open Pegasus'], startPegasus: ['Not this time', 'Open Pegasus'], completePegasus: ['Not this time', 'Open Pegasus'] } as Partial<Record<PlanAsk['id'], string[]>>,
};
/** The values to copy were there for the client alone, and not while it counts down. */
const before = (id: PlanAsk['id'], client: boolean) => ({ presses: client ? ['Stop the countdown'] : [...offered.asked[id] ?? ['Not this time']].sort(), copies: id === 'connect' && !client });

/** What the line offers, by the question whose words stand beside it: with its menu open, whose title says which one it answers. */
async function online(page: Awaited<ReturnType<typeof openLine>>['page']) {
  const groups = all(document, '.wl-app-shell__ask'), seen: Record<string, { words: string; presses: string[]; copies: boolean }> = {};
  const hosts: [string, HTMLElement, HTMLElement][] = groups.length
    ? groups.map((g) => [g.dataset.ask!, g, g]) : [['one', document.querySelector<HTMLElement>('.wl-app-shell__said')!, document.querySelector<HTMLElement>('.wl-app-shell__side')!]];
  for (const [key, said, host] of hosts) {
    const words = plain(said.querySelector('.wl-sentence')!.textContent!), presses = all(host, 'button:not([data-press="dis.ways"], [data-press="dis.values"], [data-press^="more."])').filter((b) => groups.length > 0 || !b.dataset.press?.startsWith('atc.')).map(label);
    for (const menu of all(host, '[data-press="dis.ways"]')) {
      page.click(menu);
      await tick();
      const open = document.querySelector('.wl-popover, .wl-bottom-sheet')!;
      if (groups.length) assert.ok(words.includes(plain(open.querySelector('h2')!.textContent!)), `${key}: the menu does not name its question`);
      presses.push(...all(open, '[role="menuitem"]').map(label));
      page.click(menu);
      await tick();
    }
    seen[key] = { words, presses: sorted(presses), copies: !!host.querySelector('[data-press="dis.values"]') };
  }
  return seen;
}

const calling = (s: Snapshot): Snapshot => {
  s.flight!.messages = [{ n: 1, kind: 'radio', from: 'XEXA_TWR', frequency: '120.500', at: s.now, text: 'XAMPLE1, contact me please.' }];
  return s;
};
const steps = ['failed', 'notPressed', 'alreadyConnected', 'stopped', 'file', 'fill', 'taken', 'conn'] as const;
/** What they ask is to connect: that the connection is lost is in the head, and is not asked a second time. */
const connects: readonly string[] = ['alreadyConnected', 'taken', 'conn'];

test('a step in every tone with a controller who wants to talk, and with a lost connection: both have their words, and each its own presses', async () => {
  for (const name of steps) for (const [with_, change, says] of [
    ['a call', calling, /wants to talk to you/], ['a lost connection', (s: Snapshot) => { s.flight!.offSince = s.now; return s; }, /connection lost\. ?Check vPilot and connect again/],
  ] as const) {
    const of = `${name} with ${with_}`, alone = await openLine(dispatchViews[name]()[0]), before = (await online(alone.page)).one;
    alone.end();
    const { page, sent, end } = await openLine(change(dispatchViews[name]()[0])), now = await online(page), keys = Object.keys(now), step = keys.find((k) => k !== 'stage')!;
    if (with_ === 'a lost connection' && connects.includes(name)) {
      assert.deepEqual([keys, now.one.words, now.one.presses], [['one'], before.words, before.presses], of);
      assert.match(document.querySelector('.wl-header')!.textContent!, name === 'conn' ? /Connecting/ : /VATSIM lost/, of);
      end();
      continue;
    }
    assert.equal(keys.length, 2, of);
    assert.match(now.stage.words, says, of);
    assert.deepEqual(now.stage.presses, with_ === 'a call' ? ['Clear'] : [], of);
    assert.equal(now[step].words, before.words, of);
    assert.deepEqual(now[step].presses, before.presses, of);
    // What failed is first; a call comes before what wayPoint does by itself.
    const tone = document.querySelector<HTMLElement>(`.wl-app-shell__ask[data-ask="${step}"] .wl-sentence`)!.dataset.tone;
    assert.equal(keys[0], tone === 'failed' || (with_ !== 'a call' && tone === 'turn') ? step : 'stage', of);
    assert.equal(sent.length, 0, of);
    end();
  }
});

test('every ask with every countdown and every difference: each has its words, its own presses beside them, and all that the page before offered', async () => {
  let walked = 0, together = 0;
  const places = ['pc', 'tablet', 'phone'] as const;
  for (const id of (Object.keys(askRows) as PlanAsk['id'][]).filter((x) => !onStandAsks.includes(x))) {
    for (const count of Object.keys(countdowns) as (keyof typeof countdowns)[]) for (const differs of ['none', 'tonights', 'filing', 'atOrigin'] as const) {
      const place = places[walked++ % 3], of = `${id}, countdown ${count}, difference ${differs}, ${place}`, lock = { here: place === 'pc' ? 'pc' : 'tablet' } as const;
      media.phone = place === 'phone';
      const { page, sent, end } = await openLine(at(id, count, differs), { lock }), now = await online(page);
      const client = count === 'client' || count === 'both', tracker = count === 'tracker' || count === 'both';
      // Every question that stands has its own sentence, and says what it asks.
      const own = Object.keys(now), askKey = client ? (id === 'disconnect' ? id : 'connect') : id;
      // What wants the same as the difference is one question with it, and every press of both is there once.
      const one = !client && ((differs === 'tonights' && id === 'makePlan') || (differs === 'atOrigin' && id === 'loadAtOrigin'));
      if (one) {
        const its = now[tracker ? 'differs' : 'one'];
        assert.deepEqual([...own].sort(), tracker ? ['differs', 'tracker'] : ['one'], of);
        assert.match(its.words, /Plan goes to|148 nm/, of);
        assert.deepEqual(its.presses, id === 'makePlan' ? ['Open SimBrief', 'Read plan again', 'Skip the plan', "Use the plan's airport"] : ['Not this time'], of);
        end();
        continue;
      }
      assert.deepEqual([...own].sort(), own.length === 1 ? ['one'] : [...(tracker ? ['tracker'] : []), ...(differs === 'none' ? [] : ['differs']), askKey].sort(), of);
      const asked = now[own.length === 1 ? 'one' : askKey];
      assert.ok(asked.words.includes(`Words of ${askKey}.`), `${of}: ${asked.words}`);
      // To leave an app out names it now; it is the same press.
      const asToday = askKey === 'startRest' || isStartAsk(askKey as PlanAsk['id']) ? sorted(asked.presses.map((p) => p.replace(/^Go on without .+$/, 'Not this time').replace(/^Start it( again)?$/, 'Start the rest'))) : asked.presses;
      const old = before(askKey as PlanAsk['id'], client);
      assert.deepEqual(asToday, old.presses, `${of}: the ask`);
      assert.equal(asked.copies, old.copies, `${of}: the values to copy`);
      if (tracker) { assert.match(now.tracker.words, /Refreshing your bookings/); assert.deepEqual(now.tracker.presses, offered.tracker, `${of}: the countdown`); }
      if (differs !== 'none') { assert.match(now.differs.words, /Plan goes to|Filed FL240|148 nm/); assert.deepEqual(now.differs.presses, sorted([...offered.differs[differs], ...(differs === 'tonights' ? [id === 'jumpseat' ? 'Open vAMSYS' : 'Open SimBrief'] : [])]), `${of}: the difference`); }
      if (own.length > 1) {
        together++;
        // No press of the step stands outside a question.
        assert.deepEqual(all(document, '.wl-app-shell__side [data-press^="dis."], .wl-app-shell__side [data-press="deb.leave"]').map(label), [], of);
        assert.ok(all(document, '.wl-app-shell__ask .wl-button:not(.wl-button--quiet, .wl-button--link)').length <= 1, `${of}: more than one filled`);
      }
      assert.equal(sent.length, 0, of);
      end();
    }
  }
  assert.ok(walked > 150 && together > 130, `${walked} ${together}`);
});
