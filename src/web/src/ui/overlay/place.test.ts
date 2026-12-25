import assert from 'node:assert/strict';
import { test } from 'node:test';
import { EDGE, GAP, place } from './place.ts';

const view = { width: 1280, height: 800 }, box = { width: 430, height: 300 };
const rect = (left: number, top: number, width = 200, height = 50) => ({ left, top, right: left + width, bottom: top + height });

test('under its opener with left edges in line; over it where there is no room under it', () => {
  assert.deepEqual(place(rect(100, 100), box, view), { left: 100, top: 150 + GAP, height: 800 - EDGE - 154 });
  assert.deepEqual(place(rect(100, 600), box, view), { left: 100, top: 600 - GAP - 300, height: 600 - GAP - EDGE });
});

test('it never leaves the window, from no corner and in no size', () => {
  for (const size of [box, { width: 430, height: 5000 }, { width: 200, height: 40 }]) for (const x of [0, 640, 1080]) for (const y of [0, 375, 750]) {
    const at = place(rect(x, y), size, view), high = Math.min(size.height, at.height);
    assert.ok(at.left >= EDGE && at.left + size.width <= view.width - EDGE, `${x} ${y}: left ${at.left}`);
    assert.ok(at.top >= EDGE && at.top + high <= view.height - EDGE, `${x} ${y}: ${at.top} and ${high} high`);
  }
});

test('a long list takes the larger side and scrolls there; with hardly room on either it lies over its opener', () => {
  const at = place(rect(100, 300), { width: 430, height: 2000 }, view);
  assert.deepEqual([at.top, at.height], [354, 800 - EDGE - 354]);
  // A phone's keyboard is up.
  assert.deepEqual(place(rect(20, 120), box, { width: 700, height: 280 }), { left: 20, top: EDGE, height: 280 - 2 * EDGE });
});

test('it stands past a caution under its opener, and one beside it is in nobody\'s way', () => {
  const under = place(rect(100, 100), box, view, [rect(100, 180, 300, 26)]);
  assert.equal(under.top, 206 + GAP);
  assert.equal(place(rect(100, 100), box, view, [rect(700, 180, 300, 26)]).top, 154);
  // A small one goes between the two.
  assert.equal(place(rect(100, 100), { width: 430, height: 60 }, view, [rect(100, 240, 300, 26)]).top, 154);
  for (const y of [120, 300, 500, 700]) for (const open of [0, 200, 400, 740]) {
    const caution = rect(100, y, 300, 26), at = place(rect(100, open), { width: 430, height: 900 }, view, [caution]);
    if (Math.abs(y - open) < 60) continue;
    assert.ok(at.top >= caution.bottom || at.top + at.height <= caution.top, `opener ${open}, caution ${y}: ${JSON.stringify(at)}`);
  }
});
