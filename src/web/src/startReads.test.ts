// The Start page of today asks the core in one order: the airline's lists first, then the rest.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { AirlineLists } from './state.ts';
import { act, close, document, render } from './testing/dom.ts';
import { load, loadSetup } from './testing/snapshots.ts';

after(close);

test('the form of the Start page reads before the page does', async () => {
  Object.defineProperty(document, 'hasFocus', { value: () => true, configurable: true });
  const order: string[] = [], never = (name: string) => () => { order.push(name); return new Promise<never>(() => {}); };
  const snapshot = load('start-empty');
  snapshot.setup = { ...snapshot.setup, airline: 'saved', bookForMe: true, featured: 'vamsysVatsim' };
  const page = render(snapshot, {
    setup: () => { order.push('setup'); return loadSetup('apps'); },
    lists: { view: async () => { order.push('view'); return { version: 'v1', at: 'ready', flights: [] } as unknown as AirlineLists; }, read: never('read'), events: never('events') },
  });
  await act(async () => {});
  assert.deepEqual([...new Set(order)], ['view', 'read', 'events', 'setup']);
  page.unmount();
});
