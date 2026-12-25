// What Approach in depth is drawn from in its tests, its scene and the check of the maps: invented approaches, each of one of the last 20 flights.
import type { ApproachesView, FlownApproach, Insights } from '../state.ts';
import { flown } from '../ui/gallery/flown.ts';
import { last20Views } from './last20Views.ts';
import { openLogbook, settle } from './logbook.ts';
import { historyAt } from './logbookViews.ts';
import { load } from './snapshots.ts';

export interface ApproachCase { insights: Insights; approaches: ApproachesView | 'reading' | { refused: string } }
const at = (name: string, leftOut = 0, more: Partial<FlownApproach> = {}, flights: keyof typeof last20Views = 'full') => (): ApproachCase => {
  const insights = last20Views[flights]();
  return {
    insights, approaches: {
      leftOut, approaches: flown[name].map(({ id: _, points, touchdownSpeedKt }, i): FlownApproach => {
        const { id, date, from, to, stable1000, stable500 } = insights.logbook[i];
        return { id, date, from, to, aircraft: 'XTWN', touchdownSpeedKt, stable1000, stable500, flapsReason: null, gearReason: null, points: points.map((p) => ({ ...p })), ...(i === 0 && more) };
      }),
    },
  };
};
export const approachViews = {
  ten: at('ten', 2),
  'less recorded': at('less recorded', 1, { flapsReason: 'neverMoved' }, 'seven'),
  one: at('one', 0, {}, 'one'),
  nothing: at('nothing', 0, { flapsReason: 'gap', gearReason: 'gap' }, 'not recorded'),
  none: at('none', 2, {}, 'three'),
  reading: () => ({ insights: last20Views.full(), approaches: 'reading' as const }),
  unread: () => ({ insights: last20Views.full(), approaches: { refused: "wayPoint can't read the flight file." } }),
} satisfies Record<string, () => ApproachCase>;

/** The call of the page for one of them. */
export const answerOf = ({ approaches }: ApproachCase) => (): Promise<ApproachesView> =>
  (approaches === 'reading' ? new Promise(() => {}) : 'refused' in approaches ? Promise.reject(new Error(approaches.refused)) : Promise.resolve(structuredClone(approaches)));

/** The page on Approach in depth, by its press on Insights. */
export async function openApproaches(one: ApproachCase, options: Parameters<typeof openLogbook>[2] = {}) {
  const line = await openLogbook({ told: load('vatsim-cruise'), insights: one.insights, history: historyAt() }, 'Insights', { approaches: answerOf(one), ...options }), { page } = line;
  page.click(page.button('Approach in depth'));
  // Its code comes when it is first shown.
  for (const end = Date.now() + 20_000; Date.now() < end && !page.all('#approach').length;) await settle();
  await settle();
  return line;
}
