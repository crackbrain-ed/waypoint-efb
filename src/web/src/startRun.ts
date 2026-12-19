// The words of the one run that starts a flight's programs: what it waits for, and what helps when it stands still. Pure.
import type { Starting, StartingTool } from './state.ts';
import { toolOf } from './tools.ts';
import { isAirline, isOnline } from './viewModel.ts';

export const startName = (t: StartingTool) => t.name ?? (t.id === 'pegasus' ? 'Pegasus' : toolOf(t.id).name);

/** The chain's words under Start: the names, or the first two and how many more. */
export function startNames(run: Starting | null | undefined): string {
  const names = (run?.tools ?? []).map(startName);
  return names.length > 3 ? `${names.slice(0, 2).join(', ')} and ${names.length - 2} more` : names.join(', ');
}

const heldWords: Record<NonNullable<Starting['heldFor']>, string> = { booking: 'the booking', plan: 'the plan', filing: 'the filing' };

/** What has to be seen before anything starts: "the booking, the plan and the filing". */
export function gateWords(scenario: string | null | undefined): string {
  const all = [...(isAirline(scenario) ? ['the booking'] : []), 'the plan', ...(isOnline(scenario) ? ['the filing'] : [])];
  return all.length > 1 ? `${all.slice(0, -1).join(', ')} and ${all.at(-1)}` : all[0];
}

/** The run stands still until the pilot says something. */
export const runHalted = (run: Starting | null | undefined) =>
  !!run && ((!!run.held && !!run.skipped) || run.sim === 'notReady' || run.sim === 'closed');

/** The run is on the page while something is still to come, and while it stands still. */
export const runShown = (run: Starting | null | undefined) => !!run && (run.live || runHalted(run));

/** "booked, planned and filed". */
export function gateDone(scenario: string | null | undefined): string {
  const all = [...(isAirline(scenario) ? ['booked'] : []), 'planned', ...(isOnline(scenario) ? ['filed'] : [])];
  return all.length > 1 ? `${all.slice(0, -1).join(', ')} and ${all.at(-1)}` : all[0];
}

export interface RunSays { title?: string; line: string; press: { words: string; type: 'startAnyway' | 'startRetry' } | null }

/** The one line over the programs, with the one press that helps; null while the programs speak for themselves. */
export function runSays(run: Starting, scenario: string | null | undefined): RunSays | null {
  if (run.held) {
    const step = run.heldFor ? heldWords[run.heldFor] : null;
    if (run.skipped) return { line: `You skipped ${step ?? 'a step'}. Your apps have not started.`, press: { words: 'Start the apps anyway', type: 'startAnyway' } };
    return {
      title: 'Your apps have not started yet',
      line: `They start in this order once the flight is ${gateDone(scenario)}. Stop now and nothing was started.`, press: null,
    };
  }
  const next = run.next ?? 'the next app';
  if (run.sim === 'waiting') return { line: `Waiting for MSFS, then ${next}.`, press: null };
  const retry = { words: 'Try again', type: 'startRetry' as const };
  if (run.sim === 'notReady') return { line: `MSFS was not ready after 15 minutes. ${next} has not started.`, press: retry };
  if (run.sim === 'closed') return { line: `MSFS closed. ${next} has not started.`, press: retry };
  return null;
}

/** The state of one program in words; null where its own state says it all. */
export function waitWords(run: Starting, at: number): string {
  const t = run.tools[at];
  if (run.held) return 'Waiting';
  const sim = run.tools.find((x) => x.id === 'msfs2024');
  if (t.afterSim && (run.sim === 'notReady' || run.sim === 'closed')) return 'Not started';
  if (t.afterSim && (run.sim === 'waiting' || sim?.state === 'waiting' || sim?.state === 'starting')) return 'After MSFS is ready';
  if (t.id === 'msfs2024' && run.tools[at - 1]?.id === 'activeSky') return 'After Active Sky';
  return 'Waiting';
}
