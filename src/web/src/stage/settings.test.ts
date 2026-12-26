// Where the PC alone changes something, a group of Settings says it once (V1f.25).
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { close, source } from '../testing/dom.ts';
import type { SettingRow } from './settings.ts';

after(close);
const { ON_THE_PC, PC_ONLY, pcRow, saidOnce } = await source('/src/stage/settings.ts') as typeof import('./settings.ts');
const free: SettingRow = { key: 'free', label: 'Free' }, opened = (key: string): SettingRow => ({ key, label: key, under: [pcRow(`${key}-key`, 'Key')] });

test('V1f.25: several rows of the PC have one line over them, one says it by itself, and none adds nothing', () => {
  const several = saidOnce([free, pcRow('a', 'A'), pcRow('b', 'B')]);
  assert.deepEqual(several.map((r) => [r.key, r.text, r.more, r.elsewhere]), [['a-over', PC_ONLY, undefined, PC_ONLY], ['free', undefined, undefined, undefined], ['a', undefined, undefined, PC_ONLY], ['b', undefined, undefined, PC_ONLY]]);
  assert.deepEqual(saidOnce([free, { ...pcRow('a', 'A'), more: 'Kept.' }]).map((r) => r.more), [undefined, `Kept. ${ON_THE_PC}`]);
  assert.deepEqual(saidOnce([free]), [free]);
});

test('V1f.25: a row that is open under another counts too, and the line does not come and go with the second one', () => {
  const texts = (rows: SettingRow[]) => rows.map((r) => r.text ?? r.under?.[0].more), shut = (key: string): SettingRow => ({ key, label: key }), both = [opened('one'), opened('two')];
  assert.deepEqual(texts(saidOnce(both)), [PC_ONLY, undefined, undefined]);
  assert.deepEqual(texts(saidOnce([opened('one'), shut('two')], both)), [PC_ONLY, undefined, undefined], 'the second is still shut');
  assert.deepEqual(texts(saidOnce([opened('one'), pcRow('kept', 'Kept')])), [PC_ONLY, undefined, undefined]);
  assert.deepEqual(saidOnce([shut('one'), shut('two')], both), [shut('one'), shut('two')], 'no sign, nothing to tell');
  assert.deepEqual(texts(saidOnce([opened('one'), shut('two')])), [ON_THE_PC, undefined], 'the only one says it itself');
});
