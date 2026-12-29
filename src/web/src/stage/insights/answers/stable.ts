import type { CheckId } from '../../../state.ts';
import { capital, onFlight, times, type Answered } from './words.ts';
import type { QuestionWords } from './words.ts';

/** What was out at a gate, never why. */
export const OUT: Record<CheckId, string> = {
  speed: 'the speed was not steady', sink: 'the sink rate was too high', sinkSteady: 'the sink rate was still changing', flaps: 'the flaps were not set yet', gear: 'the gear was not down yet', path: 'the glide path or localiser was off',
};
/** The approaches that ended in a landing. One before a go-around was an earlier approach, so the two are told apart. */
function at500({ notAt500, known500, goneAround }: Answered<'stable'>['values'], count: number): string {
  const around = goneAround ? ` Gone around ${times(goneAround)}.` : '';
  if (notAt500) return ` ${capital(times(notAt500))} still not stable at 500 ft, and landed.${around}`;
  return `${!known500 ? '' : known500 >= count ? ' At 500 ft every time.' : ` At 500 ft on all ${known500} wayPoint knows enough about.`}${around}`;
}

export const stable: QuestionWords<'stable'> = {
  question: 'Am I stable at 1,000 ft?',
  say: (answer, view) => {
    const { values, alone, count } = answer;
    if (!alone) return `${values.stable} of ${count} times.${at500(values, count)}`;
    if (values.stable) return `${capital(onFlight(answer, view))}, yes.`;
    const out = values.out.map((id) => OUT[id as CheckId]).filter(Boolean);
    return `Not ${onFlight(answer, view)}${out.length ? `: ${out.join(', ')}` : ''}.`;
  },
  measure: 'Stable at a gate: speed changes by 5 kt or less and spreads by 10 kt or less. Sink is 1,000 ft/min or less and steady within 400. Landing flaps are set, the gear is down and the needles are within half. '
    + 'The speed over your touchdown speed is not part of the gate. Without a reading of the needles that part is left out.',
};
