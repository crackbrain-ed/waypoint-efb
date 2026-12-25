// A flight whose stage nobody can tell: the sim is not connected, has no flight, or the aircraft does not say. The line stays with what was
// seen, and the aircraft stands where it was last placed, dim. Nothing of now is made up.
import { screenStage } from '../flightScreen.ts';
import type { Snapshot } from '../state.ts';
import { cantTellReason } from '../viewModel.ts';
import { formatTime } from '../wire/format.ts';
import { live } from '../wire/select.ts';
import { drawingOf, NO_LEVEL } from './drawing.ts';
import { headOf, simOf } from './head.ts';
import { lastStage } from './interrupted.ts';
import type { StageDrawing } from './model.ts';
import { ofPlan, row, type StageRow } from './more.ts';
import { pictureOf } from './picture.ts';
import type { StageSentence } from './sentence.ts';
import { groundSpeed, level, wind, type Page, type StageValue } from './values.ts';

/** What the sim does, in a word of today: "Loading", "Main menu". Nothing while it runs with a flight. */
export function simState(s: Snapshot): StageRow[] {
  const { name, state } = simOf(s);
  return live.sim(s) === 'running' && !live.simMainMenu(s) ? [] : [row('sim.state', name, state)];
}

/** From and to in place of a figure: they are known without the sim. */
function way(s: Snapshot): StageValue {
  const { from, to } = headOf(s);
  return { wire: 'sim.route', label: 'Flight', figure: from && to ? `${from} to ${to}` : from ? `From ${from}` : 'Free flight', word: true, code: true, state: 'ok', more: { title: 'Flight', rows: ofPlan(s) } };
}
/** When it left, else when the plan has it. */
function offBlocks(s: Snapshot): StageValue | null {
  const seen = live.figures(s)?.offBlocksAt, at = seen ?? live.planOffBlocks(s);
  if (!at) return null;
  return { wire: 'std.off', label: 'Off blocks', ...(!seen && { tag: { wire: 'std.off', text: 'plan', muted: false } }), figure: formatTime(at).slice(0, -1), unit: 'Z', state: 'ok', more: { title: 'Off blocks', rows: seen ? [row('std.off', 'Seen', formatTime(seen))] : ofPlan(s) } };
}

export function untold(s: Snapshot, page: Page): StageDrawing {
  const off = live.sim(s) === 'off', { camera, at, ground } = lastStage(live.stages(s)?.at(-1)?.id), last = page.last?.flight === live.flightId(s) ? page.last : null, why = cantTellReason(s);
  const says: StageSentence = off ? { tone: 'plain', icon: 'plug', text: 'Sim not connected.' } : { tone: 'plain', icon: 'info', text: why };
  const d = drawingOf(s, page, {
    says: [says], none: NO_LEVEL, place: { at: last?.at ?? at, placed: false }, shape: { camera, ground, along: null },
    list: { title: 'Flight', rows: [...simState(s), row('more.why', 'Stage, not read now', why)] },
    values: off ? [way(s), offBlocks(s)] : [level(s, page), groundSpeed(s, page), wind(s, page)],
  });
  if (!off) return d;
  // No sim, no wind and nobody to call: only what is known without it.
  const line = { ...d.line, winds: [], marks: [] };
  return { ...d, line, picture: pictureOf(line, headOf(s), null), atc: null };
}
/** Whether the page can't tell where the aircraft is: then its light is not known either. */
export const isUntold = (s: Snapshot): boolean => screenStage(s) === 'unknown';
