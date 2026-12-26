import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const SunMark = await part('weather/SunMark');
const mark = (props: object) => draw(h('svg', null, h(SunMark, { width: 1192, height: 384, at: { x: 300, y: 120 }, kind: 'sunset', time: 'Sunset 10:21Z', ...props }))).place;

test('the mark has its sign and its time as text', () => {
  for (const [kind, time, sign] of [['sunset', 'Sunset 10:21Z', 'moon'], ['sunrise', 'Sunrise 04:52Z', 'sun']]) {
    const place = mark({ kind, time });
    assert.equal(place.querySelector('text')!.textContent, time);
    assert.equal(place.querySelector('use')!.getAttribute('href'), `#wl-i-${sign}`);
  }
});

test('no mark when none is given, nor where the line fades out', () => {
  for (const props of [{ at: null }, { at: undefined }, { kind: undefined }, { time: null }, { at: { x: 20, y: 100 } }, { at: { x: 1190, y: 100 } }]) assert.equal(mark(props).querySelector('.wl-sun-mark'), null, JSON.stringify(props));
});

test('stars are the same still dots each time, only at night, as strong as the night', () => {
  assert.equal(mark({}).querySelector('.wl-sun-mark__star'), null);
  for (const stars of [NaN, -1, 0]) assert.equal(mark({ stars }).querySelector('circle'), null);
  const one = mark({ stars: 0.4 }).querySelector<SVGGElement>('.wl-sun-mark__stars')!, two = mark({ stars: 7 }).querySelector<SVGGElement>('.wl-sun-mark__stars')!;
  assert.equal(one.innerHTML, two.innerHTML);
  assert.deepEqual([one.style.opacity, two.style.opacity], ['0.4', '1']);
  assert.ok(one.childElementCount <= 46);
});

test('the stars stand in no lines, at every width', () => {
  for (const width of [390, 800, 1192]) {
    const all = [...mark({ stars: 1, width }).querySelectorAll('circle')].map((c) => [Number(c.getAttribute('cx')), Number(c.getAttribute('cy'))]);
    for (let turn = 0; turn < 180; turn += 2) {
      // Seen from this side: stars on a few lines leave a few wide gaps between them.
      const a = (turn * Math.PI) / 180, seen = all.map(([x, y]) => x * Math.cos(a) + y * Math.sin(a)).sort((p, q) => p - q);
      const gaps = seen.slice(1).map((v, i) => v - seen[i]).sort((p, q) => q - p), wide = gaps.slice(0, 5).reduce((p, q) => p + q, 0) / (seen.at(-1)! - seen[0]);
      assert.ok(wide < 0.6, `${width} px, ${turn} degrees: ${wide}`);
    }
  }
});

test('its words stay inside the room of the line', () => {
  assert.ok(Number(mark({ at: { x: 300, y: 380 } }).querySelector('text')!.getAttribute('y')) <= 384);
});

test('it stands clear of the faded ends, wide and on a phone, and over the steps where they reach under it', () => {
  for (const [width, fade] of [[1192, 64], [390, 32]]) for (const x of [fade + 45, width - fade - 45]) assert.equal(mark({ width, at: { x, y: 100 } }).querySelector('.wl-sun-mark'), null, `${x} of ${width}`);
  for (const [width, fade] of [[1192, 64], [390, 32]]) assert.ok(mark({ width, at: { x: fade + 47, y: 100 } }).querySelector('.wl-sun-mark'));
  const at = { x: 300, y: 200 };
  assert.ok(Number(mark({ at, floor: 275 }).querySelector('text')!.getAttribute('y')) <= 275);
  for (let floor = 150; floor < 400; floor++) {
    const sign = mark({ at, floor }).querySelector('line');
    assert.ok(sign && (Number(sign.getAttribute('y1')) - 26 >= at.y + 18 || Number(sign.getAttribute('y1')) + 23 <= at.y - 28), `steps from ${floor} push the mark onto the line`);
  }
  assert.ok(Number(mark({ at, floor: 260 }).querySelector('text')!.getAttribute('y')) < at.y - 28, 'no room between the line and the steps: it stands over the line');
});

test('where words stand under the line it stands over it, clear of what is there, and where there is no room either it is left out', () => {
  const at = { x: 300, y: 200 }, name = { left: 260, right: 330, top: 310, bottom: 330 }, y = (taken: object[]) => { const text = mark({ at, taken }).querySelector('text'); return text && Number(text.getAttribute('y')); };
  assert.equal(y([]), 327);
  const over = y([name])!;
  assert.ok(over < at.y - 28 && over > at.y - 60, String(over));
  const plane = { left: 280, right: 340, top: 130, bottom: 190 }, higher = y([name, plane])!;
  assert.ok(higher + 4 <= plane.top && higher - 47 >= 0, String(higher));
  assert.equal(y([name, { ...plane, top: 40 }]), null);
});
