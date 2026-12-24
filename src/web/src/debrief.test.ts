import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { debriefText } from './debrief.ts';
import { answers } from './insightsHome.ts';
import { levelLines } from './planProfile.ts';
import { act, close, render } from './testing/dom.ts';
import { load, loadDebrief } from './testing/snapshots.ts';

after(close);

const vital = (name: 'example' | 'cant-tell', key: string) => debriefText(loadDebrief(name)).touchdown.vitals.find((v) => v.key === key)!;
const value = (key: string) => vital('example', key).value!.map((p) => `${p.text}${p.unit ?? ''}`).join('');

async function open(name: 'example' | 'cant-tell') {
  const debrief = loadDebrief(name);
  const stand = load('on-stand');
  stand.flight!.id = debrief.id;
  const page = render(stand, { debrief: async () => debrief });
  page.click(page.button('Open the debrief'));
  await act(async () => {});
  return page;
}

test('the head, times and tops of the example flight', () => {
  const text = debriefText(loadDebrief('example'));
  assert.match(text.sub, /^Free flight · from XEXA to XEXB · Saturday 10 January · Example Twinjet · 198 nm · block time 44 min$/);
  assert.deepEqual(text.times.stops.map((s) => s.at), ['10:03Z', '10:07Z', '10:44Z', '10:47Z']);
  assert.deepEqual(text.profile.facts.map((f) => f.at), ['10:19Z', '10:29Z']);
  assert.equal(text.evening!.line, '3 min from Dispatch to pushback');
});

test('the touchdown: rate, pitch with its direction, bank as an amount', () => {
  assert.equal(value('landingRate'), '150ft/min');
  assert.equal(value('pitch'), '3.2°');
  assert.equal(vital('example', 'pitch').plan, 'nose up');
  assert.equal(value('bank'), '1.1°');
  assert.equal(vital('example', 'bank').plan, undefined);
  const down = loadDebrief('example');
  down.figures.touchdown!.pitchDeg = 2;
  assert.equal(debriefText(down).touchdown.vitals[2].plan, 'nose down');
  down.figures.touchdown!.pitchDeg = -0.01;
  assert.equal(debriefText(down).touchdown.vitals[2].plan, undefined);
});

test('what was not measured says it cannot tell, never a number', () => {
  const text = debriefText(loadDebrief('cant-tell'));
  assert.deepEqual(text.times.stops.map((s) => s.at), ['Not recorded', 'Not recorded', 'Not recorded', '19:35Z']);
  assert.ok(text.times.legs.every((leg) => leg.duration === 'Not recorded'));
  assert.ok(text.touchdown.vitals.every((v) => v.state === 'unknown' && v.value === null && v.flag === 'Not recorded'));
  assert.equal(vital('cant-tell', 'landingRate').plan, "wayPoint didn't see the sim's touchdown values change.");
  assert.equal(vital('cant-tell', 'g').plan, 'This flight has no G reading.');
  // A track that is there and can't be read is not said to be missing.
  const unread = loadDebrief('cant-tell');
  unread.figures.readable = false;
  assert.doesNotMatch(JSON.stringify([debriefText(unread).times, debriefText(unread).touchdown]), /Not recorded/);
  assert.deepEqual(text.profile.facts.map((f) => f.at), [null, null]);
  assert.equal(text.evening, null, 'no Start was pressed');
  assert.match(text.sub, /^Recorded by itself · .* · block time not recorded$/);
  assert.equal(vital('example', 'g').state, 'unknown');
});

test('G is the highest reading at the touchdown, with its method', () => {
  const g = debriefText(loadDebrief('scored')).touchdown.vitals.find((v) => v.key === 'g')!;
  assert.deepEqual([g.state, g.value, g.measure.source], ['ok', [{ text: '1.21', unit: 'g' }], 'MSFS, recorded by wayPoint at touchdown']);
  assert.match(g.measure.method, /G is the highest the sim reported from just before the contact to 2 seconds after it\.$/);
});

const titles = (page: Awaited<ReturnType<typeof open>>) => page.all('.wp-panel__title, .wp-coach__kicker').map((t) => t.textContent);

async function openNamed(name: Parameters<typeof loadDebrief>[0], change: (d: ReturnType<typeof loadDebrief>) => void = () => {}) {
  const debrief = loadDebrief(name);
  change(debrief);
  const stand = load('on-stand');
  stand.flight!.id = debrief.id;
  const page = render(stand, { debrief: async () => debrief });
  page.click(page.button('Open the debrief'));
  await act(async () => {});
  return page;
}

test('the panels of a scored debrief and of the first flight, in order', async () => {
  const rest = ['Touchdown', 'Approach, from 10 nm', 'The flight', 'Fuel by phase', 'Your evening'];
  const scored = await openNamed('scored');
  assert.deepEqual(titles(scored), ['Landing', 'Flight', 'Went well', 'One thing to try', ...rest]);
  assert.equal(scored.all('.wp-touchdown__say').length, 1);
  assert.equal(scored.all('.wp-verdict').length, 2);
  scored.unmount();
  const first = await openNamed('first');
  assert.deepEqual(titles(first), ['Your first flight with wayPoint', 'Landing', 'Went well', 'One thing to try', 'Flight', ...rest]);
  assert.equal(first.all('.wp-page__stack > .wp-coach').length, 2);
  first.unmount();
  const one = await openNamed('scored', (d) => { d.notes.splice(1); });
  assert.equal(one.all('.wp-coach').length, 1);
  assert.equal(one.all('.wp-page__row > .wp-coach').length, 0, 'a single note stands alone');
  one.unmount();
  const silent = await openNamed('first', (d) => { d.notes = []; });
  assert.equal(silent.all('.wp-page__stack, .wp-coach').length, 0);
  silent.unmount();
});

test('every figure on the page says how it was measured', async () => {
  for (const name of ['example', 'cant-tell', 'scored', 'first'] as const) {
    const page = await openNamed(name);
    // The frame draws the milestones without one.
    for (const panel of page.all('.wp-panel:not([aria-labelledby="first-title"])')) {
      const measures = panel.querySelectorAll('.wp-measure');
      assert.ok(measures.length > 0, `${name}: ${panel.textContent!.slice(0, 40)}`);
      for (const measure of measures) {
        assert.match(measure.textContent!, /Source.+Method./, name);
      }
    }
    const button = page.all('button').find((b) => b.getAttribute('aria-controls') === 'measure-times')!;
    page.click(button);
    assert.equal(page.find('#measure-times').hidden, false);
    page.unmount();
  }
});

test('a debrief that cannot be read says so and Done still works', async () => {
  const stand = load('on-stand');
  const page = render(stand, { debrief: async () => { throw new Error("wayPoint can't read the flight file."); } });
  page.click(page.button('Open the debrief'));
  await act(async () => {});
  assert.match(page.text('.wp-banner'), /can't read the flight file/);
  assert.doesNotMatch(page.text('.wp-action-bar'), /The flight is saved/);
  page.click(page.button('Done'));
  await act(async () => {});
  assert.deepEqual(page.done, ['example']);
  page.unmount();
});

/** The debrief of the session's own flight, on the stand. */
async function flown(change: (s: ReturnType<typeof load>) => void = () => {}, closed = load('start-recent')) {
  const debrief = loadDebrief('example-plan');
  debrief.plan!.callsign = 'WPT101';
  const stand = load('plan-on-stand');
  stand.flight!.id = debrief.id;
  change(stand);
  const page = render(stand, { debrief: async () => debrief, closed });
  page.click(page.button('Open the debrief'));
  await act(async () => {});
  return page;
}
const bar = (page: Awaited<ReturnType<typeof flown>>) => page.text('.wp-action-bar__text');

test('Fly on from here stands left of the filled Done, and opens Fly with the cursor in To', async () => {
  const closed = load('start-recent');
  closed.setup.featured = 'simbriefOffline';
  closed.setup.simbrief = 'saved';
  closed.offer!.from = { icao: 'XEXC', source: 'sim' };
  closed.unsentReport = 'WPT101';
  closed.stillConnected = 'WPT101';
  const page = await flown(undefined, closed);
  assert.deepEqual(page.all('.wp-action-bar__actions button').map((b) => [b.textContent, b.className]), [
    ['Fly on from here', 'wp-button wp-button--ghost wp-button--lg'], ['Done', 'wp-button wp-button--primary wp-button--lg'],
  ]);
  assert.equal(bar(page), 'The flight is saved.');
  page.click(page.button('Fly on from here'));
  await act(async () => {});
  assert.deepEqual([page.flownOn.map(([, leaves]) => leaves), page.done, page.started], [[false], [], []]);
  assert.equal(page.text('h1'), 'Fly');
  assert.equal(document.activeElement!.id, 'fly-to');
  assert.deepEqual([page.find<HTMLInputElement>('#fly-from').value, page.find<HTMLInputElement>('#fly-to').value], ['XEXC', '']);
  assert.match(page.text('#fly-from-note'), /where your aircraft stands/);
  assert.match(page.text(), /WPT101 is still connected: disconnect in vPilot\./);
  assert.match(page.text(), /The report for WPT101 was not seen as sent\. Check Pegasus before you book\./);
  page.unmount();
});

test('the line says that the report was not seen as sent, and that the press also disconnects', async () => {
  const page = await flown((s) => {
    s.flight!.disconnectsOnNext = true;
    s.flight!.asks = [{ ...(s.flight!.asks?.[0] ?? load('vamsys-complete').flight!.asks![0]), id: 'completePegasus', state: 'current' }];
  });
  assert.equal(bar(page), 'The report was not seen as sent. Send it in Pegasus first. Fly on from here also disconnects WPT101 from VATSIM.');
  page.click(page.button('Fly on from here'));
  await act(async () => {});
  assert.deepEqual(page.flownOn.map(([, leaves]) => leaves), [true]);
  page.unmount();
});

const buttons = (page: Awaited<ReturnType<typeof flown>>) => page.all('.wp-action-bar__actions button').map((b) => b.textContent);
const report = (canSend: boolean, mayBeSent = false, afterRestart = false) => (s: ReturnType<typeof load>) => {
  s.flight!.report = { canSend, mayBeSent, afterRestart };
};

test('Done with the report not sent asks first: Send it puts the question away while wayPoint sends it', async () => {
  const page = await flown(report(true));
  assert.deepEqual(buttons(page), ['Fly on from here', 'Done']);
  page.click(page.button('Done'));
  await act(async () => {});
  assert.deepEqual(page.done, [], 'nothing is finished and nothing is sent by Done');
  assert.deepEqual(page.planned, []);
  assert.equal(bar(page), 'The Pegasus report for WPT101 is not sent yet.');
  assert.equal(document.activeElement, page.find('.wp-action-bar__text'));
  assert.deepEqual(buttons(page), ['Finish without it', 'Send it']);
  assert.ok(page.find('.wp-action-bar__icon'));
  // A double click presses once.
  const send = page.button('Send it');
  page.click(send);
  page.click(send);
  await act(async () => {});
  assert.deepEqual([page.planned, page.done], [[{ type: 'reportSend' }], []]);
  assert.equal(bar(page), 'wayPoint is sending the report in Pegasus. Press Done once it is sent.');
  assert.equal(page.all('.wp-action-bar__icon').length, 0, 'no mark while it is going on');
  assert.deepEqual(buttons(page), ['Fly on from here', 'Done']);
  page.unmount();
});

test('Finish without it says so to the core and closes the debrief', async () => {
  const said: (boolean | undefined)[] = [];
  const debrief = loadDebrief('example-plan');
  const stand = load('plan-on-stand');
  stand.flight!.id = debrief.id;
  report(false)(stand);
  const page = render(stand, { debrief: async () => debrief, done: async (without) => { said.push(without); }, closed: load('start-recent') });
  page.click(page.button('Open the debrief'));
  await act(async () => {});
  page.click(page.button('Done'));
  // wayPoint may not press it: the way is Pegasus itself.
  assert.deepEqual(buttons(page), ['Finish without it', 'Open Pegasus']);
  page.click(page.button('Open Pegasus'));
  await act(async () => {});
  assert.deepEqual([page.planned, said], [[{ type: 'trackerOpen' }], []]);
  page.click(page.button('Finish without it'));
  await act(async () => {});
  assert.deepEqual(said, [true]);
  assert.equal(page.text('h1'), 'Fly');
  page.unmount();
});

test('a Done the core refuses for a report raised just now shows the question once the state says so', async () => {
  const debrief = loadDebrief('example-plan');
  const stand = load('plan-on-stand');
  stand.flight!.id = debrief.id;
  const refused = Object.assign(new Error('refused'), { code: 'report-open' });
  const page = render(stand, { debrief: async () => debrief, done: () => Promise.reject(refused) });
  page.click(page.button('Open the debrief'));
  await act(async () => {});
  page.click(page.button('Done'));
  await act(async () => {});
  assert.equal(page.text('h1'), 'Debrief');
  const now = structuredClone(stand);
  report(false)(now);
  page.update(now);
  assert.deepEqual(buttons(page), ['Finish without it', 'Open Pegasus']);
  page.unmount();
});

test('a report seen as sent brings no question', async () => {
  const page = await flown();
  page.click(page.button('Done'));
  await act(async () => {});
  assert.equal(page.done.length, 1);
  assert.equal(page.text('h1'), 'Fly');
  page.unmount();
});

test('after a restart the debrief opens by itself with the question, and says when it may already be sent', async () => {
  const debrief = loadDebrief('example-plan');
  const stand = load('plan-on-stand');
  stand.flight!.id = debrief.id;
  report(false, true, true)(stand);
  const page = render(stand, { debrief: async () => debrief });
  await act(async () => {});
  assert.equal(page.text('h1'), 'Debrief');
  assert.equal(bar(page), 'Your report may already be sent. Look in Pegasus before you press anything.');
  assert.deepEqual(buttons(page), ['Finish without it', 'Open Pegasus']);
  assert.deepEqual([page.done, page.planned], [[], []]);
  page.unmount();
});

test("It's sent on Fly ends the reminder of that flight", async () => {
  const fly = load('start-recent');
  [fly.unsentReport, fly.unsentReportFlight] = ['WPT101', 'example'];
  const page = render(fly);
  page.click(page.button("It's sent"));
  await act(async () => {});
  assert.deepEqual(page.planned, [{ type: 'reportSent' }]);
  page.unmount();
});

test('the debrief of an earlier flight has Done alone', async () => {
  const shown = render(load('start-recent'), { debrief: async () => loadDebrief('example') });
  shown.click(shown.find('.fx-recent__item'));
  await act(async () => {});
  assert.deepEqual(shown.all('.wp-action-bar__actions button').map((b) => b.textContent), ['Done']);
  shown.unmount();
});

test('the level lines are on the scale of the flown line, and none below the field', () => {
  assert.deepEqual(levelLines(null), []);
  assert.deepEqual(levelLines(500).map((l) => l.name), ['5,000 ft', 'FL100', 'FL200', 'FL300', 'FL380']);
  assert.deepEqual(levelLines(12000).map((l) => l.name), ['FL200', 'FL300', 'FL380']);
  const [low, next] = levelLines(0);
  assert.ok(next.y < low.y);
});

test('the stand, the debrief and the Insights home say the same of one flight, and judge no landing', async () => {
  const cases: [number | null, string | null, string | null][] = [
    [150, 'Landing in your band.', 'Stable at 1,000 ft.'],
    [420, 'Landing outside your band.', 'Not yet stable at 1,000 ft: speed moved by 9 kt.'],
    [null, null, null],
  ];
  for (const [rate, landing, stable] of cases) {
    const debrief = loadDebrief('scored');
    debrief.metrics['landing.rate'].value = rate;
    debrief.figures.touchdown = rate === null ? null : { ...debrief.figures.touchdown!, rateFpm: rate };
    debrief.words = { ...debrief.words!, landing, stable };
    const line = (id: string, text: string | null) => (text ? [{ id, text, before: null, strong: null, warn: false }] : []);
    debrief.summary = { ...debrief.summary!, lines: [...line('landing', landing), ...line('stable', stable)] };
    const stand = load('on-stand');
    stand.flight!.id = debrief.id;
    stand.flight!.brief = debrief.summary;
    const page = render(stand, { debrief: async () => debrief });
    const onStand = page.app.textContent!;
    for (const text of [landing, stable]) if (text) assert.ok(onStand.includes(text), `stand: ${text}`);
    page.click(page.button('Open the debrief'));
    await act(async () => {});
    const open = page.app.textContent!;
    if (stable) assert.ok(open.includes(stable), `debrief: ${stable}`);
    const home = answers(debrief)[0];
    assert.equal(home.flag, landing && landing.slice('Landing '.length, -1));
    const marks = page.all('.wp-band-mark').map((e) => e.textContent!).join(' ');
    if (rate !== null) assert.match(marks, rate === 150 ? /in your band/i : /outside your band|above your band/i);
    for (const said of [onStand, marks, home.flag ?? home.none]) assert.doesNotMatch(said, /\b(soft|firm|hard|normal) ?(landing)?\b|\bgood landing\b/i);
    page.unmount();
  }
});
