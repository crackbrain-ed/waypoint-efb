// The last flights under the page before a flight, as rows. A flight that did not finish has no debrief, so its row opens nothing.
import type { Snapshot } from '../state.ts';
import { hasDebrief } from '../flightEnd.ts';
import { kindNameOf } from '../viewModel.ts';
import { endedSay } from './ended.ts';
import { shortDate } from '../wire/format.ts';
import { live } from '../wire/select.ts';

export interface RecentRow { id: string; route: string; names?: string; date: string; aircraft: string; figure: string; recorded: false; opens: boolean }
/** `says`: why there is no row. An empty list would claim that there are no flights where the file can't be read. */
export interface Recent { rows: RecentRow[]; says: string | null }

const SHOWN = 3;
export function recentOf(s: Snapshot, town: (code: string) => string | null): Recent {
  const all = live.recent(s);
  if (!all) return { rows: [], says: "Your flights file was not read." };
  return {
    says: all.length ? null : 'No flights yet.',
    rows: all.slice(0, SHOWN).map((r): RecentRow => {
      const names = [r.from, r.to].map((code) => (code ? town(code) : null)), opens = hasDebrief(r);
      return {
        id: r.id, route: r.from ? (r.to ? `${r.from} to ${r.to}` : `From ${r.from}`) : 'Recorded by itself', ...(names[0] && names[1] && { names: `${names[0]} to ${names[1]}` }), date: shortDate(r.startedAt),
        aircraft: r.scenario ? kindNameOf(r.scenario) : '', figure: r.ended ? endedSay(r.ended) : opens ? '' : 'Ended incomplete', recorded: false, opens,
      };
    }),
  };
}
