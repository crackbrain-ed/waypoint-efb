// The Insights home and "Approach, in depth": what they show of 0, 1, 3 and more flights, and of what can't be told.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, close, render, type Page } from './testing/dom.ts';
import { anApproach, someApproaches } from './testing/approaches.ts';
import { load, loadDebrief, loadInsights } from './testing/snapshots.ts';
import { CoreError } from './answer.ts';
import { flapsAt, gearAt, lanes, pathLine } from './approaches.ts';
import { answers, flownProfile, formLines, homeNotes, notMeasured, ring, stamps, strip, weeks } from './insightsHome.ts';
import type { ApproachesView, Debrief, Insights } from './state.ts';

after(close);

const press = (page: Page, words: string, among = '.wp-nav-rail__item, .wp-tab, .ix-page .wp-button') =>
  page.click(page.all(among).find((a) => a.textContent!.trim() === words)!);

const withLatest = (name: 'full' | 'one' | 'four', change: (d: Debrief) => void = () => {}): Insights => {
  const view = loadInsights(name), latest = loadDebrief('scored');
  change(latest);
  view.home.latest = latest;
  return view;
};

async function home(view: Insights, approaches: () => Promise<ApproachesView> = async () => someApproaches(10)) {
  const page = render(load('start-recent'), { insights: async () => view, debrief: async () => loadDebrief('scored'), approaches });
  press(page, 'Logbook');
  press(page, 'Insights');
  await act(async () => {});
  return page;
}
async function depth(view: Insights, approaches: () => Promise<ApproachesView>) {
  const page = await home(view, approaches);
  press(page, 'Approach, in depth');
  await act(async () => {});
  return page;
}

test('I1: with one flight the last flight is full, the strip has 19 empty places, and the form shows now only', async () => {
  const page = await home(withLatest('one'));
  assert.match(page.text('.ix-hero'), /Last night · XMP100.*XQAA.*XQAB/);
  assert.match(page.text('.ix-score'), /77.*Stable at the gates18\/35.*Touchdown25\/25.*Pitch and bank15\/15.*Touchdown pointnot measured yet.*Flight score/);
  assert.match(page.text('.ix-answers'), /Landing150ft\/minin your band.*Stable500 ftnot yet stable at 1,000 ft.*Air time0:35has planned/);
  assert.match(page.text('.ix-next'), /Ten soft or good in a row9 to go/);
  assert.ok(page.app.querySelector('.ix-profile__flown'));
  assert.equal(page.all('.ix-col').length, 20);
  assert.equal(page.all('.ix-col[title]').length, 1);
  assert.equal(page.app.querySelector('.ix-tape__then'), null);
  assert.equal(page.all('.ix-tape__now').length, 5);
  assert.doesNotMatch(page.text('.wp-page__row'), /first 10 flights|, was /);
  page.unmount();
});

test('I2: "then" stands only where the core compares', () => {
  const view = loadInsights('full');
  assert.ok(formLines(view).every((l) => l.was !== null && l.tape!.then !== null));
  view.home.form.descent.first10 = null;
  assert.equal(formLines(view).find((l) => l.id === 'descent')!.was, null);
  view.home.form.airTime.last10 = { value: null, counted: 0, of: 10 };
  assert.equal(formLines(view).find((l) => l.id === 'air')!.tape, null);
});

test('I3: what needs a runway says so, and fuel is the plan\'s', async () => {
  const view = withLatest('full');
  const page = await home(view);
  assert.equal(page.find('.ix-parts [data-unknown]').getAttribute('title'), 'Not measured yet: wayPoint has no runway data');
  assert.match(page.text('#home-m'), /Touchdown point, centreline and crosswind: not measured yet: wayPoint has no runway data/);
  assert.match(page.text('.ix-form'), /Trip fuel, last flight3,100 kg plan/);
  page.unmount();
});

test('I4: each mark has a shape or a word of its own', async () => {
  const page = await home(withLatest('full'));
  const rates = loadInsights('full').logbook.slice(0, 20).map((r) => r.rate!);
  assert.equal(page.all('.ix-cols .ix-dot[data-kind="out"]').length, rates.slice(1).filter((r) => r < 100 || r > 300).length);
  assert.equal(page.all('.ix-cols .ix-dot[data-kind="now"]').length, 1);
  for (const word of page.all('.ix-form__word')) assert.match(word.textContent!, /\S/);
  for (const col of page.all('.ix-col[title]')) assert.match(col.querySelector('.wp-visually-hidden')!.textContent!, /at 1,000 ft, .* at 500 ft, (score \d+|no score)/);
  page.unmount();
});

test('the last flight opens its debrief, and one that can\'t be read says so', async () => {
  let page = await home(withLatest('full'));
  press(page, 'Open debrief');
  await act(async () => {});
  assert.deepEqual(page.asked, [loadInsights('full').logbook[0].id]);
  page.unmount();
  page = await home(loadInsights('full'));
  assert.match(page.text('.ix-hero'), /The recording of this flight can't be read\./);
  assert.ok(page.app.querySelector('.ix-cols'));
  page.unmount();
});

test('the answers are the core\'s words', () => {
  const d = loadDebrief('scored');
  const gate = (high: boolean | null, low: boolean | null) => {
    d.gates.find((g) => g.feet === 1000)!.stable = high;
    d.gates.find((g) => g.feet === 500)!.stable = low;
    const { value, flag } = answers(d)[1];
    return [value, flag];
  };
  assert.deepEqual(gate(true, true), ['1,000 ft', 'stable from there']);
  assert.deepEqual(gate(true, false), ['1,000 ft', 'no longer at 500 ft']);
  assert.deepEqual(gate(false, false), ['Not yet', 'not yet stable at 500 ft']);
  assert.deepEqual(gate(null, true), ['500 ft', '1,000 ft not judged']);
  assert.deepEqual(gate(true, null), ['1,000 ft', '500 ft not judged']);
  assert.deepEqual(gate(null, null), [null, null]);
  d.words = { landing: 'Landing outside your band, hardly any wind.', stable: null, times: null, airTime: 'Air time 4 min over plan. Go-around not counted.' };
  assert.deepEqual([answers(d)[0].flag, answers(d)[0].tone, answers(d)[2].flag], ['outside your band', null, '4 min over plan']);
  d.metrics['landing.rate'].value = null;
  assert.deepEqual([answers(d)[0].value, answers(d)[0].flag], [null, null]);
});

test('a firm or hard landing gets no check for its rate', () => {
  const d = loadDebrief('scored');
  for (const [word, tone] of [['soft', 'ok'], ['good', 'ok'], ['firm', null], ['hard', null], [null, 'ok']] as const) {
    d.figures.touchdown!.word = word;
    assert.deepEqual([answers(d)[0].flag, answers(d)[0].tone], ['in your band', tone]);
  }
});

test('the ring closes whatever counted, and a short level part puts its words outside', () => {
  const d = loadDebrief('scored');
  const parts = ring(d.landing!);
  assert.ok(Math.abs(parts.reduce((n, p) => n + p.length + 5, 0) - 2 * Math.PI * 42) < 0.01);
  assert.deepEqual(parts.map((p) => p.lost), [true, false, false]);
  assert.deepEqual(notMeasured(d.landing!).map((p) => p.name), ['Touchdown point']);
  const flown = flownProfile(d)!;
  assert.deepEqual(flown.marks.map((m) => [m.name, m.side, m.note]), [['Top of climb', 'left', 'as planned'], ['Top of descent', 'right', 'as planned']]);
  assert.match(flown.label, /^The flown profile over the plan, FL250/);
  d.plan = null;
  d.profile.gaps = [{ from: d.topOfClimbAt!, to: d.topOfDescentAt! }];
  assert.equal(flownProfile(d)!.plan, null);
  d.figures.landedAt = null;
  assert.equal(flownProfile(d), null);
});

test('the notes are short, and say no day', () => {
  const d = loadDebrief('scored');
  d.notes = [{ kind: 'good', topic: 'inBand', values: {}, history: 'streak', count: 9, ofLast: null }, { kind: 'try', topic: 'slowEarlier', values: {}, history: null, count: null, ofLast: null }];
  assert.deepEqual(homeNotes(d).map((n) => n.text), ['9 landings in a row in your band.', 'Slow a little earlier, before the glide path.']);
  d.notes[0] = { ...d.notes[0], history: null, count: null };
  assert.equal(homeNotes(d)[0].text, 'Landing in your band.');
});

test('the strip, the weeks and the stamps', () => {
  const view = loadInsights('full');
  assert.equal(strip(view.logbook).at(-1)!.id, view.logbook[0].id);
  assert.equal(weeks(view).at(-1), view.home.week.flights);
  const shown = stamps(view);
  assert.equal(shown.length, Math.min(4, view.airports.airports.filter((a) => a.visits > 0).length));
  assert.ok(shown.at(-1)!.home);
});

test('Sec18: absurd values and markup in a flight are text, and nothing runs off its scale', async () => {
  const view = withLatest('full', (d) => { d.metrics['landing.rate'].value = 1e9; });
  Object.assign(view.logbook[3], { rate: 1e9, blockMinutes: -5e7, registration: '<b>X</b>', callsign: '<img src=x>', from: '<b>XQAA</b>', aircraft: '<i>X</i>' });
  Object.assign(view.logbook[0], { registration: '<b>X</b>', callsign: '<img src=x>', from: '<b>XQAA</b>' });
  view.you.rate.last10.value = 1e9;
  view.home.form.descent.last10.value = 1e9;
  const page = await home(view);
  assert.match(page.text('.ix-hero'), /<img src=x>.*<b>XQAA<\/b>/);
  assert.equal(page.app.querySelector('main img'), null);
  for (const mark of page.all('.ix-cols .ix-dot, .ix-form .ix-tape__now, .ix-form .ix-tape__link')) {
    const { left, bottom, width } = (mark as HTMLElement).style;
    for (const at of [left, bottom, width].filter(Boolean)) assert.ok(parseFloat(at) >= 0 && parseFloat(at) <= 100, at);
  }
  page.unmount();
});

test('D3: none, one, three and ten approaches', async () => {
  for (const count of [0, 1, 3, 10]) {
    const page = await depth(loadInsights('full'), async () => someApproaches(count, 2));
    if (!count) assert.match(page.text('main'), /Your approaches show here after your first landing\./);
    else {
      assert.equal(page.text('main h1'), count === 1 ? 'Your approach' : `Your approach, last ${count}`);
      assert.match(page.text('.ix-crumb'), /2 flights left out: no approach was recorded/);
      assert.equal(page.all('.ix-lane__old').length, count - 1);
      assert.equal(page.all('.ix-lane__now').length, 1);
      // Nothing is usual of fewer than three others.
      assert.equal(page.all('.ix-config em').length, count === 10 ? 1 : 0);
    }
    press(page, 'Insights', '.ix-crumb .wp-button');
    assert.ok(page.app.querySelector('.ix-hero'));
    page.unmount();
  }
});

test('approaches that can\'t be read say so, with a press', async () => {
  let broken = true;
  const page = await depth(loadInsights('full'), async () => { if (broken) throw new CoreError("wayPoint can't read the flight file.", 503, 'store-unavailable'); return someApproaches(3); });
  assert.match(page.text('main'), /Couldn't read your approaches\./);
  broken = false;
  page.click(page.button('Try again'));
  await act(async () => {});
  assert.equal(page.all('.ix-lane__old').length, 2);
  page.unmount();
});

test('D6: a gap in the points is a gap in the line, and nothing is said of it', () => {
  const a = anApproach(0);
  a.points.slice(20, 26).forEach((p) => Object.assign(p, { heightFt: null, flaps: null, gearDown: null, speedKt: null }));
  assert.equal(pathLine(a.points).split('M').length - 1, 2);
  // The 4 nm to the runway are not all there: not judged.
  a.points.slice(26, 34).forEach((p) => Object.assign(p, { heightFt: null }));
  assert.ok(!lanes([a], '2026-01-10').reads.some((r) => r.strong === 'Path.'));
});

test('gear that moved inside a gap has no distance', () => {
  const a = anApproach(0);
  a.points.forEach((p) => Object.assign(p, p.distanceNm > 6 ? { gearDown: false, flaps: 2 } : p.distanceNm > 3 ? { gearDown: null, flaps: null } : { gearDown: true, flaps: 4 }));
  assert.deepEqual([gearAt(a), flapsAt(a)], [null, null]);
});

test('level at 1,000 ft far out is not the gate', () => {
  const a = anApproach(0);
  a.points.forEach((p) => Object.assign(p, { heightFt: Math.min(1000, p.distanceNm * 318.4) }));
  assert.equal(lanes([a], '2026-01-10').say!.text, 'about 30 ft below');
});

test('the gear and the flaps are told where they moved, not where the recording begins', () => {
  const a = anApproach(0, { points: anApproach(0).points.map((p) => ({ ...p, gearDown: true, flaps: 4 })) });
  assert.deepEqual([gearAt(a), flapsAt(a)], [null, null]);
  assert.ok(gearAt(anApproach(1))! < 7);
  const silent = anApproach(0, { flapsReason: 'neverMoved', points: anApproach(0).points.map((p) => ({ ...p, flaps: null })) });
  assert.match(lanes([silent], '2026-01-10').missing.join(), /^Flaps: /);
});

test('D4 and D5: no advice on the flaps, and no row for the speed', async () => {
  const page = await depth(loadInsights('full'), async () => someApproaches(10));
  assert.equal(page.all('.ix-lane').length, 1);
  assert.doesNotMatch(page.text('main'), /earlier than|one mile| kt/);
  page.unmount();
});
