import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';
import { AIRLINER, PLANE } from '../gallery/plane.ts';
import { LEVEL } from '../lib/plane.ts';

const Aircraft = await part('line/Aircraft');
const at = { drawing: PLANE, length: 128, x: 100, y: 50, pitch: 0, gear: false };
const svg = (props: object) => draw(h('svg', null, h(Aircraft, { ...at, ...props })));

test('the drawing of the scenes is the shipped one', () => {
  assert.equal(PLANE.trim(), readFileSync(new URL('../../../../../design-system/wallpapers/aircraft/a320.svg', import.meta.url), 'utf8').replaceAll('\r\n', '\n').trim());
  assert.equal(AIRLINER.trim(), readFileSync(new URL('../../../../../design-system/wallpapers/aircraft/generic-narrowbody.svg', import.meta.url), 'utf8').replaceAll('\r\n', '\n').trim());
});

test('risk 3: of a drawing with a script in it only the outlines come into the page', () => {
  const bad = '<svg viewBox="-188 -90 376 130" onload="alert(1)"><script>alert(2)</script><foreignObject><img src=x onerror="alert(3)"></foreignObject><g id="body"><path onclick="alert(4)" d="M0 0L10 0L10 10Z"/></g></svg>';
  const { place } = svg({ drawing: bad });
  assert.deepEqual([...new Set([...place.querySelectorAll('.wl-aircraft *')].map((e) => e.tagName))], ['path']);
  for (const e of place.querySelectorAll('*')) for (const { name } of e.attributes) assert.ok(!name.startsWith('on'), name);
  assert.doesNotMatch(place.innerHTML, /script|alert/);
});

test('a type nobody knows, and a file with nothing in it, is the plain plane', () => {
  for (const drawing of [null, '', '<svg viewBox="0 0 10 10"></svg>', 'not a drawing']) {
    assert.deepEqual([...svg({ drawing, gear: true }).place.querySelectorAll('path')].map((p) => p.getAttribute('d')), [...LEVEL], String(drawing));
    assert.equal(svg({ drawing }).place.querySelectorAll('path').length, LEVEL.length - 1);
  }
});

test('the wheels only where they are given, on the line; the pitch held; dim where it can\'t be placed', () => {
  const paths = (props: object) => svg(props).place.querySelectorAll('path').length, turned = (pitch: number) => /rotate\(([^)]+)\)/.exec(svg({ pitch }).find('g').getAttribute('transform')!)![1];
  assert.ok(paths({ gear: true }) > paths({}));
  assert.deepEqual([5.3, 70, -70, NaN].map(turned), ['-5.3', '-12', '5', '0']);
  const y = (props: object) => Number(/translate\(\S+ ([^)]+)\)/.exec(svg(props).find('g').getAttribute('transform')!)![1]);
  assert.equal(y({}), 50);
  assert.ok(y({ gear: true, grounded: 1 }) < 50);
  assert.equal(svg({ dim: true }).find('g').getAttribute('data-dim'), 'true');
  assert.equal(svg({}).find('g').getAttribute('data-dim'), 'false');
});
