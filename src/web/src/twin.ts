// The twin line's words, built here from the structured answer (the same convention as debrief.ts).
import { REAL_CREDIT } from './pages/settings/legal.ts';
import type { Twin } from './state.ts';
import { say } from './wire/names.ts';

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/** Every reason a look-up could not be made (the strings of RealWhy in TwinFinder.cs). */
export const reasons = ['ceiling', 'badKey', 'noCredits', 'rateLimited', 'dailyLimit', 'unreachable', 'badAnswer', 'noCallsign', 'settingsUnread', 'storeUnavailable', 'noKey'] as const;

/**
 * The failed look-ups the pilot can repair, in plain words. Every other reason shows no line: it stays in the flight's
 * record and in the log. `repair` is the press that leads to the fix: Flightradar24's sheet with the field for a new key.
 */
export const repairable: Record<string, { words: string; repair?: 'flows' }> = {
  badKey: { words: 'Real flight not looked up: {realFlights} did not accept your key.', repair: 'flows' },
  noCredits: { words: 'Real flight not looked up: your {realFlights} account has no credits left.' },
  ceiling: { words: 'Real flight not looked up: your monthly {realFlights} limit is reached.' },
};

/** The credit adsb.lol's licence (ODbL) asks for wherever its data is shown (AdsbLolPlugin.Credit). */
export const ADSB_CREDIT = REAL_CREDIT;

const dayWords = (day: string) => {
  const [, month, date] = day.split('-').map(Number);
  return `${date} ${MONTHS[month - 1]}`;
};

const timeWords = (at: string) => {
  const d = new Date(at);
  return `${String(d.getUTCHours()).padStart(2, '0')}:${String(d.getUTCMinutes()).padStart(2, '0')}Z`;
};

export const NOT_IN_DATA = "not in the real flight's data";

export const NOT_KEPT = "The real flight's details are no longer kept.";

/** Flightradar24's answer was cleared after its 30 days (RealAnswers.cs): a flight it found always had a day. */
export const cleared = (real: { source: string; outcome: string; number?: string | null; type?: string | null; day?: string | null }) =>
  real.source === 'fr24' && real.outcome === 'found' && !real.number && !real.type && !real.day;

/** The parts that are known, then the names of those the real flight's data does not give. */
export function known(parts: [name: string, value: string | null | undefined][]): string {
  const missing = parts.filter(([, value]) => !value).map(([name]) => name);
  const names = missing.length > 1 ? `${missing.slice(0, -1).join(', ')} and ${missing.at(-1)}` : missing[0];
  return [...parts.flatMap(([, value]) => value ?? []), names && `${names} ${NOT_IN_DATA}`].filter(Boolean).join(' · ');
}

export interface TwinLine { words: string; attribution: string | null; whole: boolean; repair?: 'flows' }

/**
 * One quiet line, never a guess: it names what the data does not give. `whole` when nothing is missing. Null while there is
 * nothing to say, and for a failed look-up the pilot cannot repair. The credit stands only where adsb.lol's data is shown.
 */
export function twinLine(twin: Twin | undefined | null): TwinLine | null {
  if (!twin) return null;
  const attribution = twin.source === 'adsblol' ? twin.attribution ?? ADSB_CREDIT : null;
  const seen = known([['number', twin.number], ['type', twin.type], ['off time', twin.offAt && `off ${timeWords(twin.offAt)}`]]);
  const whole = !!(twin.number && twin.type && twin.offAt);
  switch (twin.outcome) {
    case 'found': {
      if (cleared(twin)) return { words: NOT_KEPT, attribution, whole: true };
      // "today" for an earlier day would be a guess: the date is said instead.
      const when = twin.day && twin.plannedDay && twin.day !== twin.plannedDay ? dayWords(twin.day) : 'today';
      return { words: `Real flight ${when}: ${seen}`, attribution, whole };
    }
    case 'route':
      return twin.seenLive
        ? { words: `Real flight today: ${seen}`, attribution, whole }
        : { words: `Real flight on this route: ${known([['number', twin.number]])} · not seen today`, attribution, whole: !!twin.number };
    case 'none':
      return { words: 'No real flight on this route today', attribution, whole: true };
    default: {
      const said = Object.hasOwn(repairable, twin.why ?? '') ? repairable[twin.why!] : null;
      return said && { words: say(said.words), attribution: null, whole: false, ...(said.repair && { repair: said.repair }) };
    }
  }
}
