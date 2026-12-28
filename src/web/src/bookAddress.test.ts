import assert from 'node:assert/strict';
import { test } from 'node:test';
import { bookFrom, bookInto, placeFrom, stateWith, stepIn } from './bookAddress.ts';

test('the address gives a tab, and a key only as the code of a type or an airport', () => {
  const at = (search: string) => bookFrom(search);
  assert.deepEqual(at('?motion=still&p=logbook&tab=You'), { tab: 'you' });
  assert.deepEqual(at('?p=logbook&tab=Insights'), { tab: 'home' });
  assert.deepEqual(at('?p=logbook&tab=Approach'), { tab: 'home', q: 'stable' }, 'as 1.0.14 wrote it');
  assert.deepEqual(at('?p=logbook&tab=Insights&q=plan'), { tab: 'home', q: 'plan' });
  assert.deepEqual(at('?p=logbook&tab=Flights&flight=0b7c-1F'), { tab: 'logbook', flight: '0b7c-1F' });
  assert.deepEqual(at('?p=logbook&tab=Flights&set=type%3DXTWN%3Bword%3Da%253Bb'), { tab: 'logbook', set: 'type=XTWN;word=a%3Bb' });
  assert.deepEqual(at('?p=logbook&tab=Aircraft&key=XTWN'), { tab: 'type', key: 'XTWN' });
  assert.deepEqual(at('?p=logbook&tab=Airports&key=XEXA'), { tab: 'airport', key: 'XEXA' });
  assert.deepEqual(at('?p=logbook&tab=Insights&type=XTWN&range=50'), { tab: 'home', type: 'XTWN' });
  assert.deepEqual(at('?p=logbook&tab=Insights&q=stable&type=a%26b&range=all&split=to'), { tab: 'home', q: 'stable', type: 'a&b', range: 'all', split: 'to' });
  // A choice that is there and is none stays, so that its page can say so.
  for (const broken of ['range=', 'range=20&range=50', 'range=%E0%A4%A', `range=${'x'.repeat(65)}`]) assert.deepEqual(at(`?p=logbook&tab=Insights&q=stable&${broken}`), { tab: 'home', q: 'stable', range: '' }, broken);
  assert.deepEqual(at('?p=logbook&tab=You&type=XTWN&range=50'), { tab: 'you' });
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
  for (const sub of [{ tab: 'home', q: 'stable' }, { tab: 'home', type: 'a&b' }, { tab: 'home', q: 'stable', type: 'XTWN', range: '50', split: '' }, { tab: 'logbook', flight: 'f-1' }, { tab: 'logbook', set: 'type=a%26b;from=<x> & \u00e9' }, { tab: 'airport', key: 'XEXA' }, { tab: 'evenings' }] as const) assert.deepEqual(bookFrom(bookInto('', sub)), sub);
});

test('E0.1: a flight is 64 signs at most and a set 400, and none is cut', () => {
  for (const [name, most] of [['flight', 64], ['set', 400]] as const) {
    assert.deepEqual(bookFrom(`?p=logbook&tab=Flights&${name}=${'x'.repeat(most)}`), { tab: 'logbook', [name]: 'x'.repeat(most) });
    assert.deepEqual(bookFrom(`?p=logbook&tab=Flights&${name}=${'x'.repeat(most + 1)}`), { tab: 'logbook' });
    assert.equal(bookInto('', { tab: 'logbook', [name]: 'x'.repeat(most + 1) }), '?p=logbook&tab=Flights');
  }
  // Half a sign has no place in an address, and is no fault.
  assert.equal(bookInto('', { tab: 'logbook', set: '\ud800' }), '?p=logbook&tab=Flights');
  // The goal and the year are not in it.
  assert.equal(bookInto('', { tab: 'home', page: 'goal' }), '?p=logbook&tab=Insights');
});

test('risk 4: a state is read back only whole, and what else it holds stays', () => {
  const here = { sub: { tab: 'home', q: 'plan' }, depth: 2, from: { tab: 'you' } } as const, state = stateWith({ kept: 1 }, here);
  assert.deepEqual(stepIn(state, 3), here);
  assert.equal(stepIn(state, 2), null, 'deeper than the history is long');
  assert.deepEqual(stateWith(state, null), { kept: 1 });
  assert.ok(stateWith(state, here) === state, 'no change, no write');
  assert.deepEqual(placeFrom({ tab: 'you', page: 'year', key: '2025' }), { tab: 'you', page: 'year', key: '2025' });
  assert.deepEqual(placeFrom({ tab: 'home', q: 'plan', type: 'XTWN', range: 5, split: '\ud800' }), { tab: 'home', q: 'plan', type: 'XTWN' });
  const other = { kept: 1 };
  assert.ok(stateWith(other, { sub: { tab: 'you' }, depth: 0 }) === other, 'a tab writes nothing into it');
  for (const at of [null, 'home', {}, { tab: 'home', q: 'x' }, { tab: 'you', q: 'plan' }, { tab: 'logbook', flight: 'a b' }, { tab: 'logbook', set: 'x'.repeat(401) }, { tab: 'home', page: 'year' }, { tab: 'you', page: 'year', key: '25' }, { tab: 'you', key: '2025' }, { tab: 'logbook', flight: 'f', set: 's' }]) assert.equal(placeFrom(at), null, JSON.stringify(at));
});
