import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const WindRound = await part('weather/WindRound'), numbers = (d: string) => d.match(/-?[\d.]+/g)!.map(Number);

test('risk 1: in the round picture the air goes to where the words say it goes', () => {
  // Along above 0 is from behind, so up; across above 0 is from the left, so to the right.
  for (let turn = 0; turn < 360; turn += 22.5) for (const kt of [3, 20]) {
    const wind = { along: kt * Math.cos((turn * Math.PI) / 180), across: kt * Math.sin((turn * Math.PI) / 180) }, { place } = draw(h(WindRound, { wind }));
    const angle = (numbers(place.querySelector('[data-blows]')!.getAttribute('transform')!)[0] * Math.PI) / 180, all = [...place.querySelectorAll('[data-blows] .wl-wind-stream__streak')].map((s) => ({ turn: numbers(s.getAttribute('transform')!)[2], long: -numbers(/L(-[\d.]+)/.exec(s.getAttribute('d')!)![1])[0], moves: (s.parentElement as unknown as SVGElement).style }));
    assert.ok(Math.abs(Math.cos(angle) * kt - wind.across) < 0.05 && Math.abs(-Math.sin(angle) * kt - wind.along) < 0.05, `${turn}`);
    assert.ok(all.length === 15 && all.every((s) => s.turn === 0 && Math.abs(s.long / (7 + kt * 0.9) - 1) < 0.26 && Math.abs(parseFloat(s.moves.getPropertyValue('--wl-wind-stream-x')) - (7 + kt * 0.9)) < 0.06 && parseFloat(s.moves.getPropertyValue('--wl-wind-stream-y')) === 0));
  }
  for (const wind of [null, { along: 1, across: 1 }]) assert.equal(draw(h(WindRound, { wind })).place.querySelector('[data-blows]'), null);
});
