// The form before a flight without its page: what it says of the line, the foot and the light, and what it does with odd answers.
import assert from 'node:assert/strict';
import { test } from 'node:test';
import { emptyDraft } from '../startFields.ts';
import { loadSetup } from '../testing/snapshots.ts';
import { planned } from '../testing/start.ts';
import { neverByItself, routeIn } from './form.ts';
import { aroundForm, fromSetup } from './formLine.ts';

const told = (now = '2026-06-10T09:50:00Z') => { const s = planned({}); s.now = now; if (s.values) Object.assign(s.values, { simTime: undefined }); return s; };
const fly = { kind: 'planned', airline: false, online: false, scenario: 'simbriefOffline', type: 'XTWN', plan: null, hhmm: '00:10', callsign: 'XAMPLE1', row: null, identity: null, fleetEntry: null } as never;
const form = (more = {}) => ({ from: 'XEXA', to: 'XEXB', nets: { value: 'offline' }, minutes: 40, ...more }) as never;
const at = (lat: number, lon: number) => ({ lat, lon });

test('the line has the stops of the way that is chosen, and off blocks last', () => {
  const stops = (kind: string, online: boolean) => aroundForm({ s: told(), fly: { ...(fly as object), kind, online, airline: kind === 'airline' } as never, form: form(), apps: 4, ends: { from: null, to: null } as never, town: () => null }).line.nodes.map((n) => n.id);
  assert.deepEqual(stops('airline', true), ['book', 'plan', 'file', 'start', 'connect', 'off']);
  assert.deepEqual(stops('planned', false), ['plan', 'start', 'off']);
  assert.deepEqual(stops('free', false), ['start', 'off']);
});

test('how many apps start is said, and not when it is not known', () => {
  const note = (apps: number | null) => aroundForm({ s: told(), fly, form: form(), apps, ends: { from: null, to: null } as never, town: () => null }).line.nodes.find((n) => n.id === 'start')!.note;
  assert.deepEqual([null, 0, 1, 4].map(note), ['your apps', 'no apps', '1 app', '4 apps']);
});

test('no weather is claimed before a flight, and an airport that is not whole is not drawn', () => {
  const foot = (more = {}) => aroundForm({ s: told(), fly, form: form(more), apps: null, ends: { from: null, to: null } as never, town: () => 'Town' }).foot;
  assert.deepEqual(foot().map((a) => [a.icao, a.word, a.none, a.sent, a.city]), [['XEXA', 'Town', 'Weather comes after Dispatch', null, 'dim'], ['XEXB', 'Town', 'Weather comes after Dispatch', null, 'dim']]);
  assert.deepEqual(foot({ from: 'XE', to: null }), []);
});

test('the light is that of the time that is chosen, also past midnight, and of nothing where no place is known', () => {
  const heights = (hhmm: string | null, now?: string) => aroundForm({ s: told(now), fly: { ...(fly as object), hhmm } as never, form: form(), apps: null, ends: { from: at(47, 8), to: at(50, 8) } as never, town: () => null }).heights!;
  const noon = JSON.stringify(heights('11:30')), night = JSON.stringify(heights('00:10', '2026-06-10T23:50:00Z'));
  assert.notEqual(noon, night);
  assert.equal(JSON.stringify(heights('00:10', '2026-06-11T00:05:00Z')), night);
  assert.equal(aroundForm({ s: told(), fly, form: form(), apps: null, ends: { from: null, to: null } as never, town: () => null }).heights, null);
});

test('risk 8: the model holds no name on a device, even if the setup had one', () => {
  const view = loadSetup('apps');
  view.callMe = 'Captain';
  assert.equal(fromSetup(view, 'pc').name, 'Captain');
  assert.equal(fromSetup(view, 'device').name, null);
  assert.deepEqual(fromSetup(null, 'pc'), { name: null, apps: null });
});

test('risk 2: before the first flight the network is Offline until it is chosen; after one the draft is as it was', () => {
  const both = { airline: true, planned: true }, nets = (draft: object, featured: string | null) => { const d = neverByItself({ ...emptyDraft, ...draft } as never, featured, both); return [d.nets?.airline, d.nets?.planned]; };
  assert.deepEqual(nets({}, null), [false, false]);
  // Chosen for one way, it is the choice for the other too.
  assert.deepEqual(nets({ nets: { planned: true } }, null), [true, true]);
  assert.deepEqual(nets({}, 'vamsysVatsim'), [undefined, undefined]);
});

test('a route flown before is told from an airport', () => {
  assert.deepEqual([routeIn('XEXB XEXC'), routeIn('XEXB'), routeIn('')], [{ from: 'XEXB', to: 'XEXC' }, null, null]);
});
