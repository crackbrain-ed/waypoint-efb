import type { Snapshot } from '../state.ts';
import { live } from '../wire/select.ts';

/** Whether the steps of today go on beside a run that is held for one of them. */
export const waitsForStep = (s: Snapshot): boolean => { const run = live.starting(s); return !!run?.held && !!run.heldFor && !run.skipped; };
