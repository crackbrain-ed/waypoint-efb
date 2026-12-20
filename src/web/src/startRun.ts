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

export const heldWords: Record<NonNullable<Starting['heldFor']>, string> = { booking: 'the booking', plan: 'the plan', filing: 'the filing' };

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

/** The run is through, or was cut off, and not all that should run was seen running. */
export const runShort = (run: Starting | null | undefined): run is Starting => !!run && !run.held && !run.live && run.up < run.of;

/** What is missing, in words: the one program by its name, or how many run. Null when nothing is. */
export function missingWords(run: Starting): string | null {
  // Read back after a restart: what ran is looked for first.
  if (run.missing.length === 0) return runShort(run) ? 'Checking what runs' : null;
  if (run.missing.length > 1 || run.live) return `${run.up} of ${run.of} running`;
  const t = run.tools.find((x) => x.id === run.missing[0])!;
  if (t.why === 'changed') return `${startName(t)} changed`;
  return t.state === 'cantTell' ? `Can't tell if ${startName(t)} runs` : t.state === 'didntStart' ? `${startName(t)} didn't start` : `${startName(t)} is not running`;
}

/** The run with nothing missing: "3 running, 2 closed by you". */
export const doneWords = (run: Starting): string =>
  [run.up > 0 || !(run.closed || run.leftOut) ? `${run.up} running` : null, run.closed ? `${run.closed} closed by you` : null, run.leftOut ? `${run.leftOut} left out` : null].filter(Boolean).join(', ');

export interface RunSays { title?: string; line: string; press: { words: string; type: 'startAnyway' } | null }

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
  // The press is "Start the rest", and it is in its ask.
  if (run.sim === 'notReady') return { line: `MSFS was not ready after 15 minutes. ${next} has not started.`, press: null };
  if (run.sim === 'closed') return { line: `MSFS closed. ${next} has not started.`, press: null };
  return null;
}

/** Those that didn't start, told in the step while nothing is asked: the rest may still start, and a changed file has its own notice. */
export function notUpWords(run: Starting): string | null {
  if (run.held) return null;
  const notUp = run.tools.filter((t) => t.state === 'didntStart' && run.missing.includes(t.id));
  const failed = notUp.filter((t) => t.why !== 'changed').map(startName);
  return [failed.length ? `${failed.join(' and ')} didn't start.` : null,
    ...notUp.filter((t) => t.why === 'changed').map((t) => `${startName(t)} changed. Answer its notice.`)].filter(Boolean).join(' ') || null;
}

/** Why a program didn't start, short enough for its row. */
const whyNot: Record<string, string> = {
  needsAdmin: 'it asks for administrator rights', noFile: "wayPoint can't find its file", refused: "Windows didn't start it",
  badOptions: 'start options can have up to 200 characters, on one line',
  notSeen: 'it was not seen running', notRecorded: "wayPoint can't save the flight", changed: 'its file has changed',
  interrupted: 'the flight was interrupted', stopped: 'wayPoint was closed',
};

/** It ran and is gone; one with any other reason was never started. */
export const ranBefore = (t: StartingTool) => !t.why || t.why === 'gone';

/** One with start options may have ended since, its work done: wayPoint says only that it was started. */
export const upWords = (t: StartingTool) => (t.hasOptions ? 'Started' : 'Running');

export interface RowSays { icon: string; status: 'ok' | 'starting' | 'waiting' | 'failed' | 'unknown' | 'stopped'; words: string }

/** A program's row on the ticket: the mark on its left and the word on its right. `sim` is how far MSFS itself is. */
export function rowSays(run: Starting, at: number, sim: 'loading' | 'notReady' | 'closed' | null = null): RowSays {
  const t = run.tools[at];
  if (t.id === 'msfs2024' && sim === 'closed') return { icon: 'stopped', status: 'stopped', words: 'Closed' };
  if (t.id === 'msfs2024' && sim) return { icon: 'loader', status: 'starting', words: 'Loading, not ready yet' };
  switch (t.state) {
    case 'running': return { icon: 'ok', status: 'ok', words: upWords(t) };
    case 'wasRunning': return { icon: 'ok', status: 'ok', words: 'Already running' };
    case 'starting': return { icon: 'loader', status: 'starting', words: 'Starting' };
    case 'withSim': return { icon: 'hourglass', status: 'waiting', words: 'Starts with the sim' };
    case 'didntStart': return { icon: 'failed', status: 'failed', words: ["Didn't start", whyNot[t.why ?? '']].filter(Boolean).join(': ') };
    case 'cantTell': return { icon: 'unknown', status: 'unknown', words: 'Not known' };
    case 'left': return { icon: 'stopped', status: 'stopped', words: ranBefore(t) ? 'Closed' : 'Not started' };
    case 'waiting': return waits(run, at);
  }
}

function waits(run: Starting, at: number): RowSays {
  const t = run.tools[at];
  const says = (words: string): RowSays => ({ icon: 'hourglass', status: 'waiting', words });
  if (run.held) return says('Waiting');
  // MSFS closed or not ready in its time, or it didn't start at all and the run is over.
  if (t.afterSim && (run.sim === 'notReady' || run.sim === 'closed' || !run.live)) return { icon: 'stopped', status: 'stopped', words: 'Not started' };
  if (waitsForSim(run, t)) return says('Waiting for MSFS');
  const before = run.tools[at - 1];
  return says(before ? `Waiting for ${startName(before)}` : 'Waiting');
}

/** It starts once MSFS is ready, and MSFS is not. */
function waitsForSim(run: Starting, t: StartingTool): boolean {
  const sim = run.tools.find((x) => x.id === 'msfs2024')?.state;
  return !!t.afterSim && (run.sim === 'waiting' || sim === 'waiting' || sim === 'starting');
}

/** "1 already was": how many of those that run did so before; null for none. */
export function alreadyWords(run: Starting): string | null {
  const n = run.tools.filter((t) => t.state === 'wasRunning').length;
  return n === 0 ? null : `${n} already ${n === 1 ? 'was' : 'were'}`;
}

/** What a waiting program waits for, on its tile. */
export function waitWords(run: Starting, at: number): string {
  const t = run.tools[at];
  if (run.held) return 'Waiting';
  if (t.afterSim && (run.sim === 'notReady' || run.sim === 'closed')) return 'Not started';
  if (waitsForSim(run, t)) return 'After MSFS is ready';
  if (t.id === 'msfs2024' && run.tools[at - 1]?.id === 'activeSky') return 'After Active Sky';
  return 'Waiting';
}
