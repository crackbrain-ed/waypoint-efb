// Which flight of the airline's list is filled in for a route, and what the form takes of it.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { fillIn, matchOf, blank, stillOf, wantedOf } from './fillIn.ts';
import { draftOf, emptyDraft } from './startFields.ts';
import type { AirlineLists, FlightRow, Suggestion } from './state.ts';

const NOW = '2026-06-10T09:50:00Z', want = { from: 'XEXA', to: 'XEXB', aircraftType: 'XTWN' };
const row = (callsign: string, departs: string | null, more: Partial<FlightRow> = {}): FlightRow => ({ to: 'XEXB', from: 'XEXA', callsign, operator: null, types: ['XTWN'], departs, arrives: null, duration: null, days: 'Daily', today: true, scheduledAt: departs && `2026-06-10T${departs}:00Z`, ...more });
const list = (flights: FlightRow[], more: Partial<AirlineLists> = {}): AirlineLists => ({ version: 'v1', at: 'ready', readAt: NOW, from: 'XEXA', cut: false, flights, fleet: null, ...more });
const match = (view: AirlineLists | null, held: FlightRow | null = null) => { const m = matchOf(want, view, NOW, held); return m.row?.callsign ?? m.at; };

test('of several flights the one with the same type comes first, then the next to leave; one that has left comes last', () => {
  assert.equal(match(list([row('XAMPLE1', '10:05', { types: ['XJET'] }), row('XAMPLE2', '12:00'), row('XAMPLE3', '11:00', { types: ['Example Twinjet XTWN-200'] }), row('XAMPLE4', '08:00')])), 'XAMPLE3');
  assert.equal(match(list([row('XAMPLE4', '08:00'), row('XAMPLE2', '12:00')])), 'XAMPLE2');
  assert.equal(match(list([row('XAMPLE5', '10:30', { today: false }), row('XAMPLE2', '12:00')])), 'XAMPLE2', 'another day');
  assert.equal(match(list([row('XAMPLE5', '10:30', { today: false }), row('XAMPLE2', '12:00', { types: ['XJET'] })])), 'XAMPLE2', 'today goes before the same type');
  assert.equal(match(list([row('XAMPLE6', '10:30', { today: null }), row('XAMPLE2', '12:00', { types: ['XJET'] })])), 'XAMPLE2', 'a day that is not known comes after today');
  assert.equal(match(list([row('XAMPLE5', '10:30', { today: false })])), 'otherDay');
  assert.equal(match(list([row('XAMPLE1', '10:05', { types: ['XJET'] })])), 'XAMPLE1');
});

test('risk 4: a flight is picked only from a list of this airport, where both airports are the same', () => {
  assert.equal(match(list([row('XAMPLE1', '10:05')], { from: 'XEXC' })), 'unread', 'a list of another airport');
  assert.equal(match(list([row('XAMPLE1', '10:05', { from: 'XEXC' }), row('XAMPLE2', '10:10', { to: 'XEXD' })])), 'notListed', 'only one airport is the same');
  assert.equal(match(list([row('XAMPLE1', '10:05', { from: null })])), 'XAMPLE1');
  for (const at of ['signedOut', 'noAnswer', 'limited', 'reading', 'none'] as const) assert.equal(match(list([row('XAMPLE1', '10:05')], { at })), 'unread', at);
  assert.equal(match(null), 'unread');
  assert.equal(match(list([row('XAMPLE1', '10:05')], { open: { from: 'XEXA', to: 'XEXB', listName: null, listCode: 'XEXA' } })), 'unread', 'a booking is open');
});

test('only a whole list that was read says that the airline does not fly there', () => {
  assert.equal(match(list([])), 'notListed');
  assert.equal(match(list([], { cut: true })), 'unread');
  assert.equal(match(list([], { at: 'none', kept: true })), 'unread');
  assert.equal(match(list([row('XAMPLE1', '10:05')], { at: 'none', kept: true })), 'XAMPLE1', 'a kept list offers its flights');
});

test('the flight that was filled in stays while it is listed, and no other takes its place', () => {
  const was = row('XAMPLE2', '09:40'), next = row('XAMPLE1', '10:05');
  assert.equal(match(list([next, was]), was), 'XAMPLE2');
  assert.equal(match(list([next, was], { at: 'reading' }), was), 'XAMPLE2');
  assert.equal(match(list([next]), was), 'gone');
});

test('a flight in the box is gone only where a whole list of its own airport lacks it', () => {
  const was = row('XAMPLE2', '09:40'), next = row('XAMPLE1', '10:05'), seen = { row: was, airline: 'Example Air' };
  const still = (view: AirlineLists | null, airline: string | null = 'Example Air', had: typeof seen | null = seen) => { const s = stillOf(was, had, view, airline); return [s.at, s.row?.from ?? null]; };
  assert.deepEqual(still(list([next, was])), ['listed', 'XEXA']);
  assert.deepEqual(still(list([next])), ['gone', null]);
  assert.deepEqual(still(list([])), ['gone', null]);
  for (const more of [{ kept: true, at: 'none' }, { cut: true }, { at: 'reading' }, { at: 'noAnswer' }] as Partial<AirlineLists>[]) assert.deepEqual(still(list([next], more)), ['stays', 'XEXA'], JSON.stringify(more));
  const other = [row('XAMPLE4', '10:40', { from: 'XEXD' })];
  assert.deepEqual(still(list(other, { from: 'XEXD' })), ['stays', 'XEXA']);
  assert.deepEqual(still(list([{ ...was, from: null }, ...other], { from: 'XEXD' })), ['stays', 'XEXA'], 'the same callsign and time from another airport is another flight');
  const two = list(other, { from: 'XEXD' });
  for (const view of [list([next]), two, list([was])]) assert.deepEqual(still(view, 'Example Two'), ['unread', null], 'another airline never had it');
  assert.deepEqual(still(two, 'Example Two', { row: was, airline: null as never }), ['unread', null], 'nobody knew whose it was');
  assert.deepEqual(still(two, null), ['stays', 'XEXA']);
  assert.deepEqual(still(list([next], { open: { from: 'XEXA', to: 'XEXB', listName: null, listCode: 'XEXB' } })), ['unread', null]);
  assert.deepEqual([still(null), still(list([], { at: 'signedOut' })), still(list([next]), 'Example Air', null)], [['unread', null], ['unread', null], ['unread', null]]);
});

test('a booking, or nothing known, fills nothing in', () => {
  const said = (more: Partial<Suggestion>): Suggestion => ({ kind: 'wayBack', from: 'XEXA', to: 'XEXB', why: null, bookings: 'notKnown', scenario: 'vamsysVatsim', airline: 'XEA', registration: 'XX-AAA', aircraftType: 'XTWN', ...more });
  assert.deepEqual([wantedOf(said({})), wantedOf(said({ kind: 'plannedAirport' }))], [want, want]);
  assert.deepEqual([wantedOf(undefined), wantedOf(said({ kind: 'booking' })), wantedOf(said({ kind: 'none', to: null })), wantedOf(said({ from: null }))], [null, null, null, null]);
});

test('an own route takes the two airports, and nothing where From stands somewhere else', () => {
  assert.ok(blank(emptyDraft) && blank(draftOf(undefined)) && blank({ ...emptyDraft, scenario: 'justFly' }));
  const own = fillIn(emptyDraft, 'planned', want, null, 'XEXA');
  assert.deepEqual([own.planned.from, own.planned.to, own.planned.toBy, own.free === emptyDraft.free, blank(own)], [null, 'XEXB', 'suggested', true, false]);
  assert.deepEqual([fillIn(emptyDraft, 'free', want, null, null).free.from, fillIn(emptyDraft, 'free', want, null, null).free.to], ['XEXA', 'XEXB']);
  assert.ok(fillIn(emptyDraft, 'planned', want, null, 'XEXC') === emptyDraft);
  assert.ok(fillIn(emptyDraft, 'airline', want, null, 'XEXA') === emptyDraft);
});
