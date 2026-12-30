import assert from 'node:assert/strict';
import { test } from 'node:test';
import { latest } from '../../testing/homeViews.ts';
import { momentsOf } from '../../testing/momentViews.ts';
import type { FlightMoments, Reason } from '../../state.ts';
import { lastFlight } from './last.ts';
import { nowOf, placesOf } from './minutes.ts';
import { streamOf } from './stream.ts';

const slip = lastFlight(latest())!.slip!, [, , { flown: up }, { flown: down }] = slip.moments;
const flown = (change: (m: FlightMoments) => void = () => {}) => { const moments = structuredClone(momentsOf(latest().home.latest!)); change(moments); return { moments, ...streamOf(moments, slip) }; };
const side = (value: number | null, reason: Reason | null = value === null ? 'notKept' : null) => ({ value, reason });

test('risk 1: the stream has at every minute the wind its words say, and at the touchdown that of the landing', () => {
  const { moments, wind } = flown((m) => { m.rows[120].along = m.rows[120].across = null; }), at = (minute: number) => { const i = wind.findIndex((w) => w.at >= minute); return i < 0 ? undefined : wind[i].at === minute ? wind[i].kt : wind[i].kt === wind[i - 1]?.kt ? wind[i].kt : undefined; };
  let told = 0;
  for (const place of placesOf(moments, slip)) {
    const now = nowOf(moments, place, slip.base), says = now.values.find((v) => v.id === 'wind')!.text;
    if (place.at <= up! || place.at >= down!) continue;
    if (place.at === 120) { assert.deepEqual([at(120), now.wind, /which side not known/.test(says)], [null, null, true]); continue; }
    const kt = at(place.at)!;
    assert.ok(says.startsWith(`${Math.abs(kt)} kt ${kt > 0 ? 'behind' : 'ahead'}`), `${place.at}: ${kt}, ${says}`);
    assert.equal(now.wind!.along, kt);
    told++;
  }
  assert.ok(told > 90);
  assert.ok(wind.every((w) => w.at >= up! && w.at <= down!));
  assert.deepEqual(wind.at(-1), { at: down, kt: -8 });
  assert.deepEqual(wind[0], { at: up, kt: moments.rows.find((r) => r.name === 'takeOff')!.along });
  assert.notEqual(wind[0].kt, null);
  const landing = placesOf(moments, slip).filter(({ at }) => at >= down!).map((p) => nowOf(moments, p, slip.base));
  assert.deepEqual([landing[0].wind, landing[0].values.find((v) => v.id === 'wind')], [{ along: -8, across: -9 }, { id: 'wind', name: 'Wind', text: '8 kt ahead, 9 kt from the right', under: 'at the touchdown' }]);
  assert.ok(landing.slice(1).every((n) => n.wind === null));
});

test('the strongest is said once, and is one of the values', () => {
  const { most, wind } = flown(), values = wind.map((w) => Math.abs(w.kt ?? 0));
  assert.match(most!.text, new RegExp(`^${Math.max(...values)} kt ahead at most$`));
  assert.equal(Math.abs(wind.find((w) => w.at === most!.at)!.kt!), Math.max(...values));
  assert.equal(flown((m) => { for (const r of m.rows) r.along = null; m.touchdown.along = null; }).most, null);
});

test('risk 2: rough air says in words what was told and what came, and nothing is drawn that was not kept', () => {
  const met = (told: ReturnType<typeof side>) => [{ from: 120, to: 126, peakG: 1.4, told }], stretch = { from: 118, to: 130 };
  const cases = [
    [side(1), side(1), stretch, met(side(1)), ['rough air told, came', undefined], ['rough air told', 'rough air met'], []],
    [side(1), side(0), stretch, [], ['rough air told, did not come'], ['rough air told, did not come', undefined], []],
    [side(0), side(1), null, met(side(0)), [undefined, 'rough air came, not told'], [undefined, 'rough air met, not told'], []],
    [side(0), side(0), null, [], [undefined], [undefined, undefined], []],
    [side(1), side(1), null, met(side(1)), [undefined, 'rough air met'], [undefined, 'rough air met'], ['Rough air was told and came.', 'Not recorded with this flight: where rough air was told.']],
    [side(1), side(0), null, [], [undefined], [undefined, undefined], ['Rough air was told and did not come.', 'Not recorded with this flight: where rough air was told.']],
    [side(null), side(1), null, met(side(null)), [undefined, 'rough air met'], [undefined, 'rough air met'], ['Not recorded with this flight: whether rough air was told.']],
    [side(null), side(null), null, [], [undefined], [undefined, undefined], ['Not recorded with this flight: rough air.']],
    [side(0), side(null, 'gap'), null, [], [undefined], [undefined, undefined], ["wayPoint doesn't know whether rough air came."]],
  ] as const;
  for (const [told, came, where, all, over, signs, notes] of cases) {
    const s = flown((m) => { m.rough = { told, came, stretch: where, met: [...all] }; });
    assert.deepEqual([[s.told?.text, ...s.met.map((m) => m.text)], [s.signs.told, s.signs.met], s.notes], [[...over], [...signs], [...notes]], JSON.stringify([told, came]));
  }
});

test('without the take-off or the landing no wind is drawn, and one sentence says why', () => {
  const moments = momentsOf(latest().home.latest!), without = (...lost: number[]) => streamOf(moments, { ...slip, moments: slip.moments.map((m, i) => (lost.includes(i) ? { ...m, flown: null } : m)) as unknown as typeof slip.moments });
  const calm = { ...moments, rows: moments.rows.map((r) => ({ ...r, along: null })) };
  assert.deepEqual(streamOf(calm, { ...slip, moments: slip.moments.map((m, i) => (i === 2 ? { ...m, flown: null } : m)) as unknown as typeof slip.moments }).notes, [], 'no wind was read, so none is missed');
  for (const [lost, what] of [[[2], 'take-off'], [[3], 'landing'], [[2, 3], 'take-off or the landing']] as const) {
    const { wind, most, signs, notes } = without(...lost);
    assert.deepEqual([wind, most, signs.wind, notes], [[], null, undefined, [`wayPoint doesn't know the ${what}, so the wind along the way is not drawn.`]]);
  }
});

test('ATC is drawn from the minute it was seen to the first one it was not, and what was not recorded is left to the value beside it', () => {
  const { atc, moments } = flown(), online = (m: FlightMoments, i: number) => m.atc[m.rows[i].atc].state === 'station';
  moments.rows.forEach((r, i) => assert.equal(atc.some((a) => r.minute >= a.from && r.minute < a.to), online(moments, i) && i < moments.rows.length - 1, `${r.minute}`));
  const none = flown((m) => { for (const r of m.rows) r.atc = 0; });
  assert.deepEqual([none.atc, none.signs.atc, none.notes], [[], undefined, []]);
  assert.match(nowOf(none.moments, placesOf(none.moments, slip)[100], slip.base).words, /ATC where you were not recorded$/);
  assert.deepEqual(flown((m) => { for (const r of m.rows) r.atc = 3; }).notes, [], 'none seen is no gap');
});
