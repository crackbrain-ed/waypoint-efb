// What the third part of Insights is drawn from in its tests, its scene and the check of the maps: the flights of the home page, with what the core says of the next one.
import type { BeforeYouGo, FlyNext, Insights } from '../state.ts';
import { goal } from './goals.ts';
import { firstTime, ideas, planned } from './goSays.ts';
import { latest } from './homeViews.ts';
import { historyAt, type LogbookView } from './logbookViews.ts';
import { load } from './snapshots.ts';

const at = (go: { before?: BeforeYouGo; flyNext?: FlyNext }, coached = true): Insights => {
  const view = latest();
  return { ...view, before: null, flyNext: null, ...go, coaching: { ...view.coaching, open: coached, goals: coached ? [goal('descent', [true, false, true, false, true])] : [] } };
};
export const goViews = {
  planned: () => at({ before: planned() }),
  ideas: () => at({ flyNext: ideas() }),
  'first time': () => at({ before: firstTime() }, false),
  waiting: () => at({ before: planned({ from: null, waiting: 3, lines: [
    { id: 'been', on: null, words: '5 landings there in 40 flights with wayPoint. 2 other flights may have been there. 1 more can\'t be read, or was not recorded to the end.' },
    { id: 'last', on: '2025-12-27', words: "The last landing wayPoint knows enough about: 1.42 G, on the XPRP. wayPoint doesn't know the runway (it has no runway data there), nor the wind across without the runway." },
    { id: 'waiting', on: null, words: 'Still being worked out: 3 flights. Until then nothing is said of what is usual there.' }, { id: 'goal:descent', on: null, words: 'No flight yet that can be judged.' }] }) }),
  'can\'t be told since': () => at({ flyNext: ideas({ offers: ideas().offers.slice(0, 2).map((o) => ({ ...o, words: o.kind === 'way' ? "The way you came. wayPoint doesn't know the air time." : 'Longest not seen of 6 airports wayPoint knows from your flights, 2 landings there. Last seen in a session brought in. 1 more last seen that day. 3 since then may have been there: wayPoint doesn\'t know. 1 flight can\'t be read, and may have been there since.' })) }) }),
  'no place': () => at({ flyNext: ideas({ stand: { code: null, fromSim: false, reason: 'endUnknown', on: '2026-01-10', words: "wayPoint doesn't know where your last flight ended. The sim is not read now." }, offers: [] }) }),
  'no other airport': () => at({ flyNext: ideas({ offers: [] }) }),
} satisfies Record<string, () => Insights>;

/** The flight of the head is over, so Fly shows its form. */
export function onFly(insights: Insights): LogbookView {
  const told = load('vatsim-cruise');
  Object.assign(told.flight!, { status: 'completed', closed: true });
  return { told, insights, history: historyAt() };
}
