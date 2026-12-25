// The one line under the name of a place: what the place is for. "Show tips" in Settings takes it away.
import type { Snapshot } from '../state.ts';
import { places } from '../tips.ts';
import { live } from '../wire/select.ts';

/** A core that says nothing of it has it on, as it is at first. */
export const placeLine = (s: Snapshot, place: 'flows' | 'logbook' | 'settings'): string | undefined => (live.showTips(s) === false ? undefined : places[place].line);
