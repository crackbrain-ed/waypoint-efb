import assert from 'node:assert/strict';
import { test } from 'node:test';
import { onRunway, roseOf, type LandedOn } from '../../stage/insights/onRunway.ts';
import { act, createElement as h, draw, part, window } from '../../testing/ui.ts';
import { RUNWAY, ROSE, rose, WINDS_AT } from '../gallery/measures.ts';
import type { RoseLanding } from './WindRose.tsx';

const [WindRose, WindRound, RunwayView] = [await part('weather/WindRose'), await part('weather/WindRound'), await part('data/RunwayView')];
const numbers = (d: string) => d.match(/-?[\d.]+/g)!.map(Number), all = (place: Element, what: string) => [...place.querySelectorAll(`svg.wl-chart ${what}`)], num = (on: Element, name: string) => Number(on.getAttribute(name));
const show = (landings: readonly RoseLanding[], value = '') => draw(h(WindRose, { ...WINDS_AT, landings, pick: { value, press: 'example', onPick: () => {} } })).place;
const circles = (place: Element) => all(place, 'circle[fill="none"]').map((c) => ({ x: num(c, 'cx'), y: num(c, 'cy'), r: num(c, 'r') }));
const dots = (place: Element) => all(place, 'circle.wl-chart__dot').map((d) => ({ x: num(d, 'cx'), y: num(d, 'cy'), sign: d.getAttribute('data-sign') }));
const turn = (a: number) => ((a % 360) + 360) % 360, near = (a: number, b: number, by = 0.2) => Math.min(turn(a - b), turn(b - a)) <= by;

test('risk 1: 16 winds on 4 runways: the runway, the winds from above, the round picture and the words agree', () => {
  for (const runway of [60, 150, 240, 330]) for (let from = 0; from < 360; from += 22.5) {
    // As the core has them (Insights/WindParts.cs): plus from the left, plus from ahead.
    const angle = ((from - runway) * Math.PI) / 180, on = { across: Math.round(-Math.sin(angle) * 24) + 0, ahead: Math.round(Math.cos(angle) * 24) + 0 }, view = { today: '2026-12-22', band: { from: 60, to: 180 } } as Parameters<typeof onRunway>[1];
    const row: LandedOn = { id: 'a', date: '2026-12-22', from: 'XEXB', end: 'XEXA', runway: `${runway / 10}`, past: 2000, side: 10, exact: true, g: 1.2, word: 'good', rate: 150, ...on };
    const line = roseOf([row, { ...row, id: 'b' }], view, '')!, chart = onRunway([row], view)!.chart, said = line.landings[0].text, back = (Math.atan2(-on.across, on.ahead) * 180) / Math.PI + runway, where = `${runway}, from ${from}`;
    assert.ok(near(back, from, 3), where);
    assert.deepEqual(said.split(', ').filter((t) => t), [on.ahead && `${Math.abs(on.ahead)} kt ${on.ahead > 0 ? 'ahead' : 'behind'}`, on.across && `${Math.abs(on.across)} kt from the ${on.across > 0 ? 'left' : 'right'}`].filter(Boolean), where);
    // Up is the landing direction, and the wind comes from where the landing stands.
    const above = show(line.landings), [{ x: cx, y: cy }] = circles(above), [dot] = dots(above);
    assert.ok(near((Math.atan2(dot.x - cx, cy - dot.y) * 180) / Math.PI + runway, back), where);
    assert.ok(near(numbers(all(above, '[data-blows]')[0].getAttribute('transform')!)[2] + 90 + runway, back + 180), where);
    // To the right is the landing direction.
    const { place } = draw(h(RunwayView, { ...RUNWAY, ...chart })), streaks = all(place, '.wl-wind-stream__layer .wl-wind-stream__streak');
    assert.ok(streaks.length > 10 && streaks.every((s) => near(numbers(s.getAttribute('transform')!)[2] + runway, back + 180)), where);
    assert.ok(place.querySelector('.wl-chart__key')!.textContent!.includes(`the wind at touchdown: ${said}`), where);
    const round = draw(h(WindRound, { wind: chart.landings[0].air.wind })).place;
    assert.ok(near(numbers(round.querySelector('[data-blows]')!.getAttribute('transform')!)[0] + 90 + runway, back + 180), where);
  }
});

test('each landing stands at its true wind, up to both ends of the scale, and one beyond it stands on the widest circle with its wind in words', () => {
  for (const [most, winds, far] of [[20, [[0, 0], [-5, 0], [0, 10], [12, -16], [-20, 0]], false], [40, [[0, 0], [-10, 0], [0, 20], [-24, 32], [0, -40]], true], [40, [[-3, 4]], true]] as const) {
    const place = show([...winds.map(([along, across], i) => rose(i, along, across)), ...(far ? [rose(9, -27, -36)] : [])]), rings = circles(place).sort((a, b) => a.r - b.r), wide = rings.at(-1)!;
    assert.deepEqual([rings.map((r) => Math.round((r.r / wide.r) * most * 100) / 100), all(place, 'text').map((t) => parseInt(t.textContent!, 10)).sort((a, b) => a - b)], [[most / 4, most / 2, most], [most / 4, most / 2, most]]);
    for (const [i, { x, y }] of dots(place).entries()) assert.ok(Math.abs((wide.x - x) / wide.r * most - winds[i][1]) < 0.01 && Math.abs((y - wide.y) / wide.r * most - winds[i][0]) < 0.01, `${winds[i]}`);
    // Each line runs from its landing towards the aircraft.
    for (const [x, y, dx, dy] of (all(place, '.wl-runway-view__across')[0].getAttribute('d')!.match(/M[^M]+/g) ?? []).map(numbers)) assert.ok(near((Math.atan2(dy, dx) * 180) / Math.PI, (Math.atan2(wide.y - y, wide.x - x) * 180) / Math.PI, 2), `${x} ${y}`);
    assert.equal(all(place, '[data-beyond]').length, far ? 1 : 0);
    if (!far) continue;
    const [tip] = all(place, '[data-beyond] path').map((p) => numbers(p.getAttribute('d')!)), out = Math.hypot(tip[0] - wide.x, tip[1] - wide.y);
    assert.ok(Math.abs(out - wide.r - 7) < 0.2, 'its sign points out');
    assert.equal(place.querySelector('div[data-beyond]')!.textContent, 'Beyond the drawing: 10 Dec, XEXB to XEXA, runway 24, 27 kt ahead, 36 kt from the right.');
  }
});

test('hollow is farther off the centreline, small is not known, and the key names what is drawn', () => {
  const place = show([rose(0, -5, 5, false), rose(1, -9, 5, null), rose(2, -9, -5)]);
  assert.deepEqual(dots(place).map((d) => d.sign), ['out', 'none', 'in']);
  assert.deepEqual([...place.querySelectorAll('.wl-chart__key li')].map((k) => k.textContent), ['within 20 ft of the centreline', 'farther off', 'centreline not known', 'newest']);
});

test('risk 3: of 60 landings only the chosen one has streaks, three at most, between it and the aircraft', () => {
  let value = 'gone';
  const at = () => h(WindRose, { ...WINDS_AT, landings: ROSE, pick: { value, press: 'example', onPick: (id: string) => { value = id; again(at()); } } }), { place, find, again } = draw(at());
  for (let i = 0; i < 60; i++) {
    const [ring] = all(place, '.wl-runway-view__newest'), blows = all(place, '[data-blows]'), kt = Math.hypot(...Object.values(ROSE[59 - i].wind));
    assert.equal(all(place, '.wl-chart__dot').length, 60);
    if (blows.length) {
      const [x, y] = numbers(blows[0].getAttribute('transform')!), shape = blows[0].querySelector('clipPath rect')!, { x: cx, y: cy } = circles(place)[0], far = Math.hypot(num(ring, 'cx') - cx, num(ring, 'cy') - cy);
      assert.ok(Math.abs(x - num(ring, 'cx')) < 0.1 && Math.abs(y - num(ring, 'cy')) < 0.1);
      assert.ok(num(shape, 'x') >= 10 && num(shape, 'x') + num(shape, 'width') <= far - 15, 'they end before the aircraft');
    } else assert.ok(kt < 6, `${kt} kt without its air`);
    assert.equal(all(place, '.wl-wind-stream__streak').length, blows.length * 3);
    act(() => { find('[role="slider"]').dispatchEvent(new window.KeyboardEvent('keydown', { key: 'ArrowLeft', bubbles: true, cancelable: true })); });
  }
  assert.equal(value, 'f0');
});
