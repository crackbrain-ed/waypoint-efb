// The page before a flight asks the core in one order: the airline's lists, then a new reading of them, then its events.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import type { AirlineLists } from './state.ts';
import { close, document } from './testing/dom.ts';
import { openLine, tick } from './testing/line.ts';
import { load } from './testing/snapshots.ts';

after(close);

test('the lists are looked at first, then read once, then the events', async () => {
  Object.defineProperty(document, 'hasFocus', { value: () => true, configurable: true });
  const order: string[] = [], never = (name: string) => () => { order.push(name); return new Promise<never>(() => {}); };
  const snapshot = load('start-empty');
  snapshot.setup = { ...snapshot.setup, airline: 'saved', bookForMe: true, featured: 'vamsysVatsim' };
  const { sent, end } = await openLine(snapshot, {
    lists: { view: async () => { order.push('view'); return { version: 'v1', at: 'ready', flights: [] } as unknown as AirlineLists; }, events: never('events') },
  });
  await tick();
  assert.deepEqual([...new Set(order)], ['view', 'events']);
  assert.deepEqual(sent.map((s) => s.url).filter((u) => u.startsWith('/api/airline/')), ['/api/airline/read'], 'and the reading is asked for once');
  end();
});

test('the page says that the flights are read only when the core reads them', async () => {
  for (const at of [undefined, 'ready', 'reading'] as const) {
    const snapshot = load('start-empty');
    snapshot.setup = { ...snapshot.setup, airline: 'saved', bookForMe: true, featured: 'vamsysVatsim' };
    if (at) Object.assign(snapshot, { lists: { version: 'v1', at } });
    const { end } = await openLine(snapshot, { lists: { view: () => new Promise<never>(() => {}) } });
    await tick();
    const said = document.body.textContent!;
    assert.deepEqual([/Reading your flights/.test(said), /Check the flights again|Not read yet/.test(said)], [at === 'reading', false], at);
    end();
  }
});
