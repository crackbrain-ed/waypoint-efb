import assert from 'node:assert/strict';
import { test } from 'node:test';
import type { FlightMoments } from '../../state.ts';
import { latest } from '../../testing/homeViews.ts';
import { momentsOf } from '../../testing/momentViews.ts';
import { formatNumber } from '../../wire/format.ts';
import { lastFlight } from './last.ts';
import { nowOf, placesOf, standing } from './minutes.ts';
import { spanOf, type Part, type Slip } from './slip.ts';

const PARTS: Part[] = ['before', 'out', 'air', 'in', 'stand'], OF_STAGE: Record<string, Part> = { 'Taxi out': 'out', Climb: 'air', Cruise: 'air', Descent: 'air', Approach: 'air', 'Taxi in': 'in', 'On stand': 'stand' };
type Evening = { told: FlightMoments; slip: Slip };
/** An evening with these minutes after Dispatch for off blocks, take-off, landing and on stand; nothing was recorded between the two of `none`. */
function evening(times: number[], none?: [number, number]): Evening {
  const view = latest((d) => { const at = (i: number) => new Date(Date.parse(d.start!.at!) + times[i] * 60_000).toISOString(); Object.assign(d.figures, { offBlocksAt: at(0), takeOffAt: at(1), landedAt: at(2), onBlocksAt: at(3) }); });
  return { told: momentsOf(view.home.latest!, none), slip: lastFlight(view)!.slip! };
}
/** The same evening that ended at a row, without the moments that were not seen. */
const without = ({ told, slip }: Evening, unseen: number[], rows: FlightMoments['rows']): Evening => {
  const end = rows.at(-1)!.minute;
  return { told: { ...told, rows }, slip: { ...slip, end, moments: slip.moments.map((m, i) => (unseen.includes(i) ? { ...m, flown: null } : i === 4 ? { ...m, flown: end } : m)) as Slip['moments'] } };
};

test('risks 1 and 2: at every row, in every part and at each of its edges the place, the values and the part are of that one row', () => {
  const usual = evening([64.3, 78.6, 179.4, 185.04]), taxi = usual.told.rows[70];
  const cases: Record<string, [Evening, moves: Part[]]> = {
    usual: [usual, PARTS],
    'whole minutes': [evening([64, 78, 179, 185]), PARTS],
    'a gap in the taxi': [evening([64, 78, 179, 185], [66, 72]), PARTS],
    'a gap in the air': [evening([64, 78, 179, 185], [120, 140]), PARTS],
    'a taxi in of 30 s': [evening([64.3, 78.6, 184.4, 184.9]), PARTS],
    stopped: [without(usual, [3, 4], usual.told.rows.slice(0, 131)), ['before', 'out']],
    'back to the stand': [without(usual, [2, 3], [...usual.told.rows.slice(0, 65), ...Array.from({ length: 25 }, (_, i) => ({ ...taxi, minute: 65 + i })), { ...taxi, minute: 90, phase: 10 }]), ['before', 'stand']],
  };
  for (const [name, [{ told, slip }, moves]] of Object.entries(cases)) {
    const places = placesOf(told, slip);
    assert.equal(places.length, told.rows.length, name);
    places.forEach((place, i) => {
      const row = told.rows[i], of = `${name}, ${row.minute}`, { values } = nowOf(told, place, slip.base), text = (id: string) => values.find((v) => v.id === id)!.text;
      assert.ok(Math.abs(place.at - row.minute) < 0.06 && place.row === row, of);
      const chosen = standing(slip, places, place.at);
      assert.ok(chosen.now === i && chosen.place === place, of);
      assert.equal(text('time'), `${new Date(slip.base + place.at * 60_000).toISOString().slice(11, 16)}Z`, of);
      assert.equal(place.part, OF_STAGE[text('stage')] ?? 'before', of);
      const down = row.ground ?? place.part !== 'air';
      assert.equal(place.ground, down, of);
      assert.equal(text('height'), down ? 'on the ground' : row.height === null ? 'not known' : `about ${formatNumber(Math.round(row.height / 100) * 100)} ft`, of);
    });
    assert.deepEqual(PARTS.filter((part) => spanOf(slip.moments, part)), moves, name);
    for (const part of moves) {
      const { from, end } = spanOf(slip.moments, part)!, { place } = standing(slip, places, part), own = places.filter((p) => p.at >= from && (p.at < end || part === 'stand'));
      if (own.length) assert.ok(own.includes(place as typeof own[number]) && own.every((p) => Math.abs(p.at - (from + end) / 2) >= Math.abs(place!.at - (from + end) / 2)), `${name}, ${part}: ${place!.at}`);
      else assert.deepEqual([part, place!.part, place!.at], ['in', 'stand', slip.end], name);
      assert.equal(standing(slip, places, from).place, places.find((p) => p.at >= from), `${name}, the edge of ${part}`);
      // Before the rows are read it stands there already.
      if (own.length) assert.ok(Math.abs(standing(slip, [], part).place!.at - place!.at) < 1e-6 && standing(slip, [], part).place!.part === part, `${name}, ${part}`);
    }
  }
});

test('whether it was on the ground is not known where neither the sim nor the times say it', () => {
  const { told, slip } = evening([64, 78, 179, 185], [70, 184]), ground = (unseen: number[], at: number) => placesOf(told, { ...slip, moments: slip.moments.map((m, i) => (unseen.includes(i) ? { ...m, flown: null } : m)) as Slip['moments'] })[at].ground;
  assert.deepEqual([ground([], 75), ground([], 100), ground([], 180), ground([3, 4], 100), ground([2, 3], 100), ground([1, 2], 75)], [true, false, true, null, null, null]);
});
