import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { test } from 'node:test';
import { qrModules, qrPath } from './qr.ts';
import { modulesFromPath } from '../../testing/qrRead.ts';

const URL_TEXT = 'http://192.168.0.20:9317/';

test('the matrix is square with a size of 21 + 4k', () => {
  const modules = qrModules(URL_TEXT);
  assert.ok(modules.length >= 21 && (modules.length - 21) % 4 === 0);
  assert.ok(modules.every((row) => row.length === modules.length));
});

test('the three finder patterns are in their corners', () => {
  const m = qrModules(URL_TEXT);
  const n = m.length;
  const finder = (top: number, left: number) => {
    for (let r = 0; r < 7; r++) for (let c = 0; c < 7; c++) {
      const ring = r === 0 || r === 6 || c === 0 || c === 6;
      const core = r >= 2 && r <= 4 && c >= 2 && c <= 4;
      assert.equal(m[top + r][left + c], ring || core, `${top + r},${left + c}`);
    }
  };
  finder(0, 0);
  finder(0, n - 7);
  finder(n - 7, 0);
});

test('the same text always gives the same matrix', () => {
  const rows = (text: string) => qrModules(text).map((row) => row.map((d) => (d ? '1' : '0')).join('')).join('\n');
  assert.equal(rows(URL_TEXT), rows(URL_TEXT));
  assert.notEqual(rows(URL_TEXT), rows('http://192.168.0.21:9317/'));
  assert.equal(createHash('sha256').update(rows(URL_TEXT)).digest('hex'), PINNED);
});

test('the path draws exactly the dark modules', () => {
  const m = qrModules(URL_TEXT);
  const path = qrPath(m, 4);
  const dark = m.flat().filter(Boolean).length;
  const drawn = [...path.matchAll(/M(\d+) (\d+)h(\d+)v1h-\d+z/g)];
  assert.equal(drawn.reduce((sum, d) => sum + Number(d[3]), 0), dark);
  // A run starts after a light module or at the edge.
  for (const [, x, y] of drawn) {
    const col = Number(x) - 4;
    assert.ok(col === 0 || !m[Number(y) - 4][col - 1]);
  }
  assert.ok(drawn.length < dark);
});

const PINNED = 'a75203a8ac9ccf4ef045b03522ece367c8f4110e35096a0cdb698e9526efbc38';

test('modulesFromPath(qrPath(m)) round-trips', () => {
  const m = qrModules('http://192.168.0.20:9317/');
  assert.deepEqual(modulesFromPath(qrPath(m), 4), m);
});
