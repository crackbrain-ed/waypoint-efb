import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { click, createElement as h, draw, part } from '../../testing/ui.ts';

const NetState = await part('shell/NetState');
const css = readFileSync(new URL('../../../../../design-system/line/components/net-state.css', import.meta.url), 'utf8');
const STATES = ['notYet', 'connecting', 'online', 'lost', 'away', 'offline', 'unknown'];

test('seven states, each with its words and its mark', () => {
  for (const state of STATES) {
    const { find } = draw(h(NetState, { state, text: `Words of ${state}`, press: 'net.menu', onPress: () => {} }));
    const button = find<HTMLButtonElement>('button');
    assert.equal(button.dataset.state, state);
    assert.equal(button.textContent, `Words of ${state}`);
    assert.ok(button.querySelector('.wl-net-state__mark'));
    assert.equal(button.dataset.v, 'head.net');
    assert.equal(button.dataset.press, 'net.menu');
  }
});

test('the ring turns only while wayPoint connects', () => {
  const work = (props: object) => draw(h(NetState, { text: 'x', ...props })).find('.wl-net-state').dataset.work;
  assert.equal(work({ state: 'connecting', work: true }), 'on');
  assert.equal(work({ state: 'connecting' }), 'off');
  for (const state of STATES.filter((s) => s !== 'connecting')) assert.equal(work({ state, work: true }), 'off', state);
  assert.deepEqual([...css.matchAll(/^.*infinite.*$/gm)].map(([line]) => line.includes('[data-state="connecting"][data-work="on"]')), [true]);
});

test('risk 2: lost is amber and bold, with a mark of its own shape and with its word', () => {
  assert.match(css, /\.wl-net-state\[data-state="lost"\] \{ color: var\(--wl-color-caution\); font-weight: var\(--wl-weight-strong\); \}/);
  assert.match(css, /\[data-state="lost"\] \.wl-net-state__mark \{ border-radius: 0; background: currentColor; transform: rotate\(45deg\); \}/);
  assert.equal(css.match(/--wl-color-caution/g)!.length, 1, 'no other state is amber');
  assert.equal(css.match(/font-weight/g)!.length, 1, 'no other state is bold');
  // Its contrast on both grounds and under every sky is held by check-tokens.mjs: amber is one of the colours of words there.
  assert.match(readFileSync(new URL('../../../../../design-system/line/tools/check-tokens.mjs', import.meta.url), 'utf8'), /caution/);
});

test('while the page has lost wayPoint no state looks as if it were of now: muted, an empty mark, and nothing turns', () => {
  const { find } = draw(h(NetState, { state: 'connecting', text: 'Connecting', work: true, old: true })), mark = find('.wl-net-state').dataset;
  assert.deepEqual([mark.old, mark.work], ['true', 'off']);
  assert.match(css, /\.wl-net-state\[data-old\] \{ color: var\(--wl-color-muted\);/);
});

test('it opens its menu, or is only told', () => {
  let told = 0;
  const { find } = draw(h(NetState, { state: 'online', text: 'Online', open: true, onPress: () => { told++; } }));
  click(find('button'));
  assert.equal(told, 1);
  assert.equal(find('button').getAttribute('aria-haspopup'), 'menu');
  assert.equal(find('button').getAttribute('aria-expanded'), 'true');
  assert.equal(draw(h(NetState, { state: 'online', text: 'Online' })).place.querySelector('button'), null);
});

test('shorter words stand beside the long ones, and the style shows one of the two', () => {
  const { find } = draw(h(NetState, { state: 'notYet', text: 'Not online yet', short: 'Not online' }));
  assert.equal(find('.wl-net-state__long').textContent, 'Not online yet');
  assert.equal(find('.wl-net-state__short').textContent, 'Not online');
  assert.match(css, /\n  \.wl-net-state__short \{ display: none; \}/);
  assert.match(css, /@media \(max-width: 700px\) \{ \.wl-net-state__long \{ display: none; \} \.wl-net-state__short \{ display: inline; \} \}/);
});
