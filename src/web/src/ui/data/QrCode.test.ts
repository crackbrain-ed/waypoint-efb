import assert from 'node:assert/strict';
import { test } from 'node:test';
import { createElement as h, draw, part } from '../../testing/ui.ts';
import { qrModules, qrPath } from '../lib/qr.ts';

const QrCode = await part('data/QrCode');
const text = 'http://192.0.2.20:9317/';

test('the code is that of the address, with a light margin of four and whole pixels, and has a name', () => {
  const { find } = draw(h(QrCode, { text, label: 'Code for this address' })), svg = find('svg'), size = qrModules(text).length + 8;
  assert.deepEqual([svg.getAttribute('viewBox'), Number(svg.getAttribute('width')) % size, svg.getAttribute('aria-label')], [`0 0 ${size} ${size}`, 0, 'Code for this address']);
  assert.equal(find('path').getAttribute('d'), qrPath(qrModules(text), 4));
});

test('without an address there is no code', () => assert.equal(draw(h(QrCode, { text: '', label: 'Code' })).place.innerHTML, ''));
