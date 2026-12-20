import assert from 'node:assert/strict';
import { after, mock, test } from 'node:test';
import { changes } from './changed.ts';
import type { Vital } from './flightScreen.ts';
import { act, close, createElement, createRoot, document, source } from './testing/dom.ts';

after(close);

const vital = (key: string, text: string | null, extra: Partial<Vital> = {}): Vital => ({
  key, label: key, icon: 'x', value: text === null ? null : [{ text }], state: text === null ? 'unknown' : 'ok',
  measure: { source: 'sim', stale: false, method: '' }, ...extra,
});

test('runway 27 to 09 is a change with was 27', () => {
  assert.deepEqual([...changes([vital('runway', '27')], [vital('runway', '09')])], [['runway', { was: '27' }]]);
});

test("not known to 1013 is not a change", () => {
  assert.equal(changes([vital('qnh', null)], [vital('qnh', '1013')]).size, 0);
});

test('the same value is not a change', () => assert.equal(changes([vital('qnh', '1013')], [vital('qnh', '1013')]).size, 0));

test('squawk null to 4321 is not a change, and a first read is not one either', () => {
  assert.equal(changes([vital('squawk', null)], [vital('squawk', '4321')]).size, 0);
  assert.equal(changes(null, [vital('squawk', '4321')]).size, 0);
});

test('a vital the pilot does not watch is left alone, a state word is watched', () => {
  assert.equal(changes([vital('altitude', '1000')], [vital('altitude', '2000')]).size, 0);
  assert.equal(changes([vital('gear', 'Up', { words: true })], [vital('gear', 'Down', { words: true })]).size, 1);
});

test('a changed runway is wrapped in wp-changed with its old value, then unwrapped after 2.6 s', async () => {
  const { useChanged, VitalBox, CHANGED_MS } = await source('/src/components/VitalBox.tsx');
  const Band = ({ vitals }: { vitals: Vital[] }) => {
    const marked = useChanged(vitals);
    return vitals.map((v) => createElement(VitalBox, { vital: v, key: v.key, changed: marked.get(v.key) }));
  };
  assert.equal(CHANGED_MS, 2600);
  mock.timers.enable({ apis: ['setTimeout'] });
  const host = document.body.appendChild(document.createElement('div'));
  const root = createRoot(host);
  act(() => root.render(createElement(Band, { vitals: [vital('runway', '27')] })));
  assert.equal(host.querySelectorAll('.wp-changed').length, 0);
  act(() => root.render(createElement(Band, { vitals: [vital('runway', '09')] })));
  assert.equal(host.querySelector('.wp-changed')?.textContent, '09');
  assert.equal(host.querySelector('.wp-changed__was')?.textContent, 'was 27');
  act(() => mock.timers.tick(CHANGED_MS));
  assert.equal(host.querySelectorAll('.wp-changed, .wp-changed__was').length, 0);
  act(() => root.unmount());
  host.remove();
  mock.timers.reset();
});
