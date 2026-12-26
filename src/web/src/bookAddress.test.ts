import assert from 'node:assert/strict';
import { test } from 'node:test';
import { bookFrom, bookInto } from './bookAddress.ts';

test('the address gives a tab, and a key only as the code of a type or an airport', () => {
  const at = (search: string) => bookFrom(search);
  assert.deepEqual(at('?motion=still&p=logbook&tab=You'), { tab: 'you' });
  assert.deepEqual(at('?p=logbook&tab=Insights'), { tab: 'home' });
  assert.deepEqual(at('?p=logbook&tab=Approach'), { tab: 'approach' });
  assert.deepEqual(at('?p=logbook&tab=Aircraft&key=XTWN'), { tab: 'type', key: 'XTWN' });
  assert.deepEqual(at('?p=logbook&tab=Airports&key=XEXA'), { tab: 'airport', key: 'XEXA' });
  // Anything else is left out, and never a fault.
  assert.deepEqual(at('?p=logbook'), { tab: 'logbook' });
  assert.deepEqual(at('?p=logbook&tab=nothing'), { tab: 'logbook' });
  assert.deepEqual(at('?p=logbook&tab=You&key=XEXA'), { tab: 'you' });
  for (const key of ['%3Cimg%3E', 'xexa', 'A', 'ABCDEFGHI', '../x', '']) assert.deepEqual(at(`?p=logbook&tab=Airports&key=${key}`), { tab: 'airports' }, key);
  for (const none of ['', '?motion=still', '?p=settings&tab=You', '?p=logbook&p=logbook']) assert.equal(at(none), null, none);
});

test('the address is written over, with what else it holds, and takes no key that is no code', () => {
  assert.equal(bookInto('?motion=still', { tab: 'you' }), '?motion=still&p=logbook&tab=You');
  assert.equal(bookInto('?motion=still&p=logbook&tab=You', { tab: 'type', key: 'XTWN' }), '?motion=still&p=logbook&tab=Aircraft&key=XTWN');
  assert.equal(bookInto('?motion=still&p=logbook&tab=Aircraft&key=XTWN', { tab: 'home' }), '?motion=still&p=logbook&tab=Insights');
  assert.equal(bookInto('?motion=still', { tab: 'type', key: 'Not told' }), '?motion=still&p=logbook&tab=Aircraft');
  assert.equal(bookInto('?motion=still&p=logbook&tab=You', null), '?motion=still');
  assert.equal(bookInto('?p=logbook', null), '');
  for (const sub of [{ tab: 'approach' }, { tab: 'airport', key: 'XEXA' }, { tab: 'evenings' }] as const) assert.deepEqual(bookFrom(bookInto('', sub)), sub);
});
