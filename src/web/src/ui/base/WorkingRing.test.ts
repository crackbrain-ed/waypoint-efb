import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';

const WorkingRing = await part('base/WorkingRing');
const ring = (props: object) => {
  const { find, place } = draw(h(WorkingRing, { icon: 'power', ...props }));
  return { work: find('.wl-working-ring').dataset.work, filled: place.querySelector<SVGElement>('.wl-working-ring__fill')?.style.getPropertyValue('stroke-dasharray'), hidden: find('.wl-working-ring').getAttribute('aria-hidden') };
};

test('without a share it turns only while something is at work', () => {
  assert.deepEqual(ring({ work: true }), { work: 'on', filled: '', hidden: 'true' });
  assert.deepEqual(ring({ work: false }), { work: 'off', filled: undefined, hidden: 'true' });
});

test('with a share it fills and does not turn, and never past its ends', () => {
  assert.deepEqual([0.5, 0, 1, 7, -1, NaN].map((share) => ring({ work: true, share })), ['50 100', '0 100', '100 100', '100 100', '0 100', '0 100'].map((filled) => ({ work: 'off', filled, hidden: 'true' })));
});

test('nothing done yet draws no dot', () => {
  const ends = (share: number) => draw(h(WorkingRing, { icon: 'power', work: true, share })).find<SVGElement>('.wl-working-ring__fill').style.getPropertyValue('stroke-linecap');
  assert.deepEqual([0, 0.5].map(ends), ['butt', '']);
});

test('the style turns it at work only, and never in still mode', () => {
  const css = readFileSync(new URL('../../../../../design-system/line/components/working-ring.css', import.meta.url), 'utf8');
  assert.deepEqual([...css.matchAll(/([^\n{}]+)\{[^{}]*animation:([^;]+);/g)].map(([, selector, value]) => [selector.trim(), value.trim().split(' ')[0]]), [
    ['.wl-working-ring[data-work="on"] .wl-working-ring__ring', 'wl-working-ring'],
    ['[data-wl-motion="still"] .wl-working-ring .wl-working-ring__ring', 'none'],
    // The second step of the ladder.
    ['[data-wl-motion="quiet"] .wl-working-ring .wl-working-ring__ring, [data-wl-motion="plain"] .wl-working-ring .wl-working-ring__ring', 'none'],
  ]);
  // Wherever it stands without a share it is the plain ring, not a part of one.
  for (const how of ['still', 'quiet', 'plain']) assert.ok([...css.matchAll(/([^\n{}]+)\{ stroke: none; \}/g)].some(([, on]) => on.split(',').some((o) => o.trim() === `[data-wl-motion="${how}"] .wl-working-ring[data-work="on"] .wl-working-ring__fill`)), how);
});
