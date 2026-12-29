// The descent, and the approach as its last part: how far the runway is, the level against the plan's, and how fast it goes down.
import type { Snapshot } from '../state.ts';
import { formatNumber } from '../wire/format.ts';
import { live } from '../wire/select.ts';
import { drawingOf, NO_LEVEL } from './drawing.ts';
import { airPlace, DOWN } from './linePlace.ts';
import type { StageDrawing } from './model.ts';
import { airList, flaps, planRow, planWeight, threeDegrees } from './more.ts';
import { inUse, runway, runwayAside } from './runway.ts';
import type { StageSentence } from './sentence.ts';
import { airspeed, groundSpeed, landing, level, offPlan, ON_PLAN, placedNow, runwayAhead, verticalSpeed, wind, type Page } from './values.ts';

/** High or low against the plan, or on it. Without the plan's level here nothing is said. */
function againstPlan(s: Snapshot, page: Page): StageSentence | null {
  const off = placedNow(s, page).state === 'ok' ? offPlan(s, page) : null;
  if (off === null) return null;
  return { tone: 'plain', icon: 'stage-descent', text: Math.abs(off) < ON_PLAN ? 'On the planned descent.' : `${formatNumber(Math.abs(off))} ft ${off > 0 ? 'above' : 'below'} the planned descent.` };
}
function toRunway(s: Snapshot): StageSentence | null {
  const { runway } = inUse(s, 'to');
  return runway === null ? null : { tone: 'plain', icon: 'stage-approach', text: `Approach to runway ${runway}.` };
}

function down(s: Snapshot, page: Page, title: string, says: StageSentence | null, three: boolean): StageDrawing {
  // Off the plan's route nothing tells the miles, and the runway in use stands by itself.
  const first = runwayAhead(s, page), alone = first?.wire === 'air.run' ? null : runway(s, page, 'to'), rate = verticalSpeed(s, page, 'Descent rate', three);
  return drawingOf(s, page, {
    says: [says], none: NO_LEVEL,
    list: airList(s, page, title, { more: [...(first?.wire === 'air.run' || alone ? [] : runwayAside(s, page, 'to')), ...(three && !rate ? threeDegrees(s, page) : []), ...flaps(s, page), ...planRow('more.fuel.landing', 'Landing fuel', planWeight(s, live.planLandingFuel(s))), ...planRow('more.alternate', 'Alternate', live.plan(s)?.alternate)] }),
    values: [first, level(s, page, true), airspeed(s, page), groundSpeed(s, page), wind(s, page), rate, landing(s, page), alone],
    place: airPlace(s, page, 'descent'), shape: { camera: DOWN, points: 'level', along: live.track(s) ?? null },
  });
}
export const descent = (s: Snapshot, page: Page): StageDrawing => down(s, page, 'Descent', againstPlan(s, page), false);
export const approach = (s: Snapshot, page: Page): StageDrawing => down(s, page, 'Approach', toRunway(s), true);
