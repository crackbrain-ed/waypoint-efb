import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { act, close, window } from './testing/dom.ts';
import { openLine } from './testing/line.ts';
import { load } from './testing/snapshots.ts';

after(close);

const withPin = { locked: false, pinSet: true, waitSeconds: 0, asksWaiting: 0, here: 'pc' as const };
const fire = (type: string) => act(() => {
  window.document.body.dispatchEvent(new window.Event(type, { bubbles: true }));
});

test('input is reported at most once in 15 s, only for touch, keys and the wheel', async () => {
  let now = 1_000_000;
  const realNow = Date.now;
  Date.now = () => now;
  try {
    let reports = 0;
    const { page, end } = await openLine(load('climb'), { lock: withPin, input: () => { reports++; } });
    fire('mousemove');
    assert.equal(reports, 0);
    fire('pointerdown');
    fire('keydown');
    fire('wheel');
    assert.equal(reports, 1);
    now += 14_999;
    fire('pointerdown');
    assert.equal(reports, 1);
    now += 1;
    fire('keydown');
    assert.equal(reports, 2);
    // A new snapshot is not input.
    page.update(load('cruise'), false, withPin);
    assert.equal(reports, 2);
    // Locked: nothing is heard.
    now += 60_000;
    page.update(null, false, { ...withPin, locked: true });
    fire('pointerdown');
    assert.equal(reports, 2);
    end();
  } finally {
    Date.now = realNow;
  }
});

test('without a PIN input is not reported', async () => {
  let reports = 0;
  const { end } = await openLine(load('climb'), { input: () => { reports++; } });
  fire('keydown');
  assert.equal(reports, 0);
  end();
});
