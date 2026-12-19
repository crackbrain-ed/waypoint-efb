import assert from 'node:assert/strict';
import { test } from 'node:test';
import { applyRoot, defaultLook, lookOf, rootAttributes } from './look.ts';
import type { Snapshot } from './state.ts';

test('a snapshot without look reads the defaults', () => {
  assert.deepEqual(lookOf(null), defaultLook);
  assert.deepEqual(lookOf({} as Snapshot), defaultLook);
});

test('look values from the snapshot win', () => {
  assert.deepEqual(lookOf({ look: { panelOpacity: 80, showTips: false, reduceMotion: true } } as Snapshot), { panelOpacity: 80, showTips: false, reduceMotion: true });
});

test('root attributes: nothing at the defaults, tips and motion when changed, panels only over a picture', () => {
  assert.deepEqual(rootAttributes(defaultLook, false), {});
  assert.deepEqual(rootAttributes({ panelOpacity: 80, showTips: false, reduceMotion: true }, false), { 'data-tips': 'off', 'data-motion': 'reduced' });
  assert.deepEqual(rootAttributes({ ...defaultLook, panelOpacity: 80 }, true), { '--panel-opacity': '80%' });
});

test('applyRoot sets and then removes', () => {
  const set = new Map<string, string>();
  const root = {
    setAttribute: (n: string, v: string) => set.set(n, v), removeAttribute: (n: string) => set.delete(n),
    style: { setProperty: (n: string, v: string) => set.set(n, v), removeProperty: (n: string) => set.delete(n) },
  } as unknown as HTMLElement;
  applyRoot(root, { 'data-tips': 'off', '--panel-opacity': '80%' });
  assert.deepEqual([...set], [['data-tips', 'off'], ['--panel-opacity', '80%']]);
  applyRoot(root, {});
  assert.equal(set.size, 0);
});
