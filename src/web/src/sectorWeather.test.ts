import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { after, test } from 'node:test';
import { close, render } from './testing/dom.ts';
import { frame, print, tree } from './testing/skeleton.ts';
import { load } from './testing/snapshots.ts';
import type { SectorWeather, Snapshot } from './state.ts';

after(close);

const at = (s: Snapshot, time: string) => `${s.now.slice(0, 10)}T${time}:00+00:00`;
const reads = (s: Snapshot, from: number | null, kt: number | null, air: number | null) => {
  for (const [key, value] of [['windFrom', from], ['windSpeed', kt], ['temperature', air]] as const) {
    s.values[key] = { value, state: value === null ? 'unavailable' : 'ok', at: s.sim.lastSampleAt, reason: value === null ? 'notReported' : null };
  }
};
const told = (s: Snapshot, sector: Partial<SectorWeather>): SectorWeather => (s.flight!.sector = {
  gate: 'topOfDescent', winds: [{ ident: 'TALGA', fromDeg: 285, kt: 40 }, { ident: 'ARLIS', fromDeg: 290, kt: 44 }, { ident: 'DENOV', fromDeg: 290, kt: 36 }, { ident: 'TOD', fromDeg: 295, kt: 31 }],
  more: 4, warnings: [], read: 'whole', readAt: at(s, '19:12'), ...sector,
});
const warning = (s: Snapshot, more: Partial<SectorWeather['warnings'][number]> = {}): SectorWeather['warnings'][number] =>
  ({ kind: 'turbulence', near: 'ARLIS', aheadNm: 195, from: null, until: at(s, '22:00'), topFt: 38000, levelTold: true, ...more });
const cruise = (change: (s: Snapshot) => void = () => {}, name: 'vatsim-cruise' | 'vatsim-climb' = 'vatsim-cruise') => {
  const s = load(name);
  reads(s, 285, 38, -56);
  told(s, {});
  change(s);
  return s;
};
const box = (root: ParentNode) => [...root.querySelectorAll('.ol-wx')].find((b) => b.querySelector('.ol-box__title')!.textContent!.startsWith('On this sector'));
const lines = (s: Snapshot, lost = false) => {
  const page = render(s, { lost });
  const said = [...box(page.app)!.querySelectorAll('.ol-wx__warned li')].map((l) => l.textContent);
  page.unmount();
  return said;
};

test('the box is that of the frames: climb, cruise with a warning and without one, not placed, paused', () => {
  const climb = (s: Snapshot) => {
    reads(s, 262, 41, -29);
    told(s, { gate: 'topOfClimb', winds: [{ ident: 'MIRVO', fromDeg: 268, kt: 46 }, { ident: 'TOC', fromDeg: 275, kt: 52 }], more: 0 });
  };
  const cases: [string, Snapshot][] = [
    ['17 f6', cruise(climb, 'vatsim-climb')],
    ['17 f7', cruise((s) => { s.flight!.sector!.warnings = [warning(s)]; })],
    // ARLIS has no wind on the plan, nor has the gate.
    ['17 f50', cruise((s) => { told(s, { winds: [{ ident: 'TALGA', fromDeg: 285, kt: 40 }, { ident: 'DENOV', fromDeg: 290, kt: 36 }, { ident: 'TOD', fromDeg: null, kt: null }], more: 1 }); })],
    ['17 f51', cruise((s) => { delete s.flight!.sector; s.flight!.place = { cantTell: 'The aircraft is more than 50 nm from the plan route.' }; })],
    ['17 f43', cruise((s) => { climb(s); Object.assign(s.sim, { state: 'paused', since: new Date(Date.parse(s.now) - 6 * 60_000).toISOString() }); }, 'vatsim-climb')],
  ];
  for (const [id, s] of cases) {
    const page = render(s);
    const [mine, drawn] = [box(page.app)!, box(frame(id))!];
    const words = (b: Element) => [...b.querySelectorAll('.ol-box__title, li, .ol-read')].map((e) => e.textContent!.replace(/\s+/g, ' ').trim());
    assert.deepEqual(words(mine), words(drawn), id);
    assert.equal(print(tree(mine)), print(tree(drawn)), id);
    assert.deepEqual([...mine.querySelectorAll('use')].map((u) => u.getAttribute('href')), [...drawn.querySelectorAll('use')].map((u) => u.getAttribute('href')), id);
    // Under the route ahead in the climb, over the arrival's weather in cruise.
    const stack = (b: Element) => [...b.closest('.ol-stack')!.querySelectorAll('.ol-box__title')].map((t) => t.textContent!.replace(/X[A-Z]{3}.*/, '').replace(/Until.*/, ''));
    assert.deepEqual(stack(mine), stack(drawn), id);
    page.unmount();
  }
});

test('each stage has the weather of the part being flown', () => {
  const titles = (name: Parameters<typeof load>[0]) => {
    const page = render(load(name));
    const found = page.all('.ol-wx .ol-box__title').map((t) => t.textContent!.replace(/(X[A-Z]{3}|sector).*/, '$1'));
    page.unmount();
    return found;
  };
  assert.deepEqual(titles('vatsim-taxi-out'), ['Weather at XEXA']);
  assert.deepEqual(titles('vatsim-climb'), ['On this sector']);
  assert.deepEqual(titles('vatsim-cruise'), ['On this sector', 'Weather at XEXB']);
  assert.deepEqual(titles('vatsim-descent'), ['Weather at XEXB']);
  // Without a plan the sim's readings are all there is.
  assert.deepEqual(titles('climb'), ['On this sector']);
  assert.deepEqual(lines(load('climb')), ['No plan, so only what the sim reads']);
  assert.deepEqual(titles('interrupted-restart'), []);
});

test('the outside air stands once', () => {
  for (const name of ['vatsim-climb', 'vatsim-cruise', 'climb', 'cruise'] as const) {
    const page = render(load(name));
    assert.equal(page.app.textContent!.split('Outside air').length - 1, 1, name);
    page.unmount();
  }
});

test('V11, risk 1: a name from the plan and one in a warning are text', () => {
  const evil = '<script>alert(1)</script><img src=x onerror=alert(1)>';
  const s = cruise((s) => { told(s, { winds: [{ ident: evil, fromDeg: 285, kt: 40 }], warnings: [warning(s, { near: evil })] }); });
  const page = render(s);
  const b = box(page.app)!;
  assert.equal(b.textContent!.split(evil).length - 1, 2);
  assert.equal(b.querySelectorAll('script, img').length, 0);
  page.unmount();
  for (const file of ['components/WeatherCard.tsx', 'sectorWeather.ts']) {
    assert.doesNotMatch(readFileSync(new URL(`./${file}`, import.meta.url), 'utf8'), /dangerouslySetInnerHTML|innerHTML|outerHTML|insertAdjacentHTML/, file);
  }
});

test('V11, risk 3: a plan wind says plan, and what the sim reads names MSFS and its age', () => {
  const rows = (s: Snapshot, lost = false) => {
    const page = render(s, { lost });
    const found = [...box(page.app)!.querySelectorAll('.ol-rows li')].map((l) => ({
      label: l.querySelector('.ol-rows__k')!.textContent!, source: l.querySelector('small')?.textContent ?? null, flag: l.querySelector('.wp-vital__flag')?.textContent ?? null, state: l.getAttribute('data-state'),
    }));
    page.unmount();
    return [found.filter((r) => / here$/.test(r.label)), found.filter((r) => !/ here$/.test(r.label))];
  };
  const [sim, plan] = rows(cruise());
  assert.deepEqual([sim.length, plan.length], [2, 4]);
  for (const r of sim) assert.deepEqual([r.source, r.flag], ['MSFS, just now', null]);
  for (const r of plan) assert.deepEqual([r.source, r.flag, r.state], [null, 'plan', 'plan']);
  // An old reading looks old, the plan's stays the plan's.
  for (const [s, lost] of [[cruise((s) => { s.sim.state = 'paused'; }), false], [cruise(), true]] as const) {
    const [was, still] = rows(s, lost);
    for (const r of was) { assert.equal(r.state, 'stale'); assert.equal(r.source, 'MSFS'); assert.match(r.flag!, /^Stale/); }
    assert.deepEqual(still, plan);
  }
  const [none] = rows(cruise((s) => reads(s, null, null, null)));
  for (const r of none) assert.deepEqual([r.source, r.flag, r.state], ['MSFS', 'Not known', 'unknown']);
});

test('V11, risk 4: without the core no warning stands, as nobody sees it end', () => {
  const s = cruise((s) => { s.flight!.sector!.warnings = [warning(s)]; });
  s.flight!.warning = { kind: 'turbulence', near: 'ARLIS', fromNm: 195, toNm: 270, text: 'Severe turbulence warned around ARLIS' };
  assert.deepEqual(lines(s), ['Severe turbulence near ARLIS, up to FL380, until 22:00Z']);
  assert.deepEqual(lines(s, true), ["Can't tell the warnings now"]);
  const page = render(s, { lost: true });
  assert.doesNotMatch(page.app.textContent!, /Severe turbulence/);
  assert.equal(page.all('.ol-g-warn').length, 0);
  page.unmount();
});

test('a warning says where, how high and until when, and what was not read is said', () => {
  const of = (more: Parameters<typeof warning>[1]) => lines(cruise((s) => { s.flight!.sector!.warnings = [warning(s, more)]; }))[0];
  assert.equal(of({ kind: 'storms', aheadNm: 0 }), 'Thunderstorms here near ARLIS, up to FL380, until 22:00Z');
  assert.equal(of({ near: null, topFt: 12000 }), 'Severe turbulence in 195 nm, up to 12,000 ft, until 22:00Z');
  assert.equal(of({ topFt: null, levelTold: false, from: '2026-01-10T21:00:00+00:00' }), 'Severe turbulence near ARLIS, level not told, from 21:00Z until 22:00Z');
  assert.equal(of({ topFt: null }), 'Severe turbulence near ARLIS, until 22:00Z');
  const read = (more: Partial<SectorWeather>) => lines(cruise((s) => { told(s, more); }));
  assert.deepEqual(read({}), ['No storm or turbulence warnings on this stretch']);
  assert.deepEqual(read({ read: 'part' }), ['Warnings not read in full']);
  assert.deepEqual(read({ read: 'none', readAt: null }), ['Warnings not read']);
  assert.deepEqual(read({ read: 'over' }), ["Can't tell the warnings: those read are over"]);
  // Over midnight UTC the time stays a plain one.
  assert.deepEqual(lines(cruise((s) => {
    s.now = '2026-01-10T23:50:00+00:00';
    s.flight!.sector!.warnings = [warning(s, { until: '2026-01-11T00:30:00+00:00' })];
  })), ['Severe turbulence near ARLIS, up to FL380, until 00:30Z']);
});

test('waypoints left out are counted, and a gate without a wind says so', () => {
  const said = (more: Partial<SectorWeather>) => {
    const page = render(cruise((s) => { told(s, more); }));
    const b = box(page.app)!;
    const found = [b.querySelector('.ol-rows + .ol-read')?.textContent ?? null, [...b.querySelectorAll('.ol-rows li')].at(-1)!.textContent];
    page.unmount();
    return found;
  };
  const [talga, gate, bare] = [{ ident: 'TALGA', fromDeg: 285, kt: 40 }, { ident: 'TOD', fromDeg: 295, kt: 31 }, { ident: 'XEXB', fromDeg: null, kt: null }];
  assert.deepEqual(said({}), ['4 more waypoints before top of descent', 'Wind at top of descent295° 31 kt plan']);
  assert.deepEqual(said({ winds: [talga, gate], more: 0 }), [null, 'Wind at top of descent295° 31 kt plan']);
  assert.deepEqual(said({ gate: 'landing', winds: [talga, bare], more: 1 }), ['1 more waypoint before landing', 'Wind at XEXBNot on the plan']);
  // With none of them named there is no "more".
  assert.deepEqual(said({ gate: 'landing', winds: [bare], more: 3 }), ['3 waypoints before landing, no wind on the plan', 'Wind at XEXBNot on the plan']);
});
