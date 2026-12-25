// The page of the events as its scene of the gallery holds it: what the page's own hook gives, in a page that is open.
import type { Snapshot } from '../state.ts';
import { act, createElement, createRoot, document, source } from './dom.ts';
import { CHOSEN, eventsViews, lists, type EventsCase } from './eventsViews.ts';
import { openEvents, steady } from './openEvents.ts';

const { useEventsPage } = await source('/src/pages/fly/useEventsPage.ts') as typeof import('../pages/fly/useEventsPage.ts');
const { globe, words } = await source('/src/stage/events.ts') as typeof import('../stage/events.ts');
const { headOf } = await source('/src/stage/head.ts') as typeof import('../stage/head.ts');
const { places } = await source('/src/pages/registry.ts') as typeof import('../pages/registry.ts');
const { StartContext } = await source('/src/startView.ts') as typeof import('../startView.ts');
const { draftOf } = await source('/src/startFields.ts') as typeof import('../startFields.ts');

async function dataOf(one: EventsCase) {
  const { actions, end } = await openEvents({ ...one, press: undefined }), told: Snapshot = one.flight ?? one.before.snapshot;
  let held!: ReturnType<typeof useEventsPage>, airport = one.picked ?? null;
  const root = createRoot(document.body.appendChild(document.createElement('div')));
  const Probe = () => { held = useEventsPage({ told: told as never, lost: false, actions, still: true }); return null; };
  const show = () => root.render(createElement(StartContext.Provider, { value: {
    draft: draftOf(told.offer), change: () => {}, reads: { view: async () => structuredClone(lists(one)), events: () => (one.events === 'reading' ? new Promise(() => {}) : one.events === 'gone' ? Promise.reject(new Error('no answer')) : Promise.resolve(structuredClone(one.events))) } as never,
    events: { flight: one.flight ? null : CHOSEN, airport, open: () => {}, show: (code: string) => { airport = code; show(); }, back: () => {}, fly: () => {}, wanted: { current: null } },
  } }, createElement(Probe)));
  act(show);
  await steady(4);
  for (const [press, text] of one.press ?? []) { act(() => { if (press === 'evt.all') held.onWhose(!held.all); else throw new Error(`${press} ${text}`); }); await steady(2); }
  const { page, said, flights, picked } = held, { callsign, from, to: arrives, free, meta, clock } = headOf(told as never);
  act(() => root.unmount());
  end();
  return JSON.parse(JSON.stringify({ header: { callsign, from, to: arrives, free, meta: meta || undefined, clock }, page, said, flights, picked }));
}
export async function drawnEvents() {
  const drawn: Record<string, unknown> = {};
  for (const [name, make] of Object.entries(eventsViews)) drawn[name] = await dataOf(make());
  // The files of the design hold no address of the net: the scene puts it before the name again.
  return JSON.parse(JSON.stringify({ places, words, globe, drawn }).replaceAll('"https://', '"'));
}
