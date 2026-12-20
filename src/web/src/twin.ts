// The twin line's words, built here from the structured answer (the same convention as debrief.ts).
import type { Twin } from './state.ts';

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

/** Why a lookup could not be made, in words (the strings of RealWhy in TwinFinder.cs). */
export const whyWords: Record<string, string> = {
  ceiling: 'monthly credit ceiling reached',
  badKey: 'Flightradar24 did not accept the key',
  noCredits: 'Flightradar24 says the account has no credits',
  rateLimited: 'asked too often, trying again later',
  dailyLimit: "adsb.lol's daily limit reached",
  unreachable: 'no answer',
  badAnswer: 'an answer wayPoint could not read',
  noCallsign: 'no callsign in the plan',
  settingsUnread: 'settings not read',
  storeUnavailable: 'the flight store is closed',
  noKey: 'no Flightradar24 key',
};

const dayWords = (day: string) => {
  const [, month, date] = day.split('-').map(Number);
  return `${date} ${MONTHS[month - 1]}`;
};

const timeWords = (at: string) => {
  const d = new Date(at);
  return `${String(d.getUTCHours()).padStart(2, '0')}:${String(d.getUTCMinutes()).padStart(2, '0')}Z`;
};

export const NOT_IN_DATA = "not in the real flight's data";

/** The parts that are known, then the names of those the real flight's data does not give. */
export function known(parts: [name: string, value: string | null | undefined][]): string {
  const missing = parts.filter(([, value]) => !value).map(([name]) => name);
  const names = missing.length > 1 ? `${missing.slice(0, -1).join(', ')} and ${missing.at(-1)}` : missing[0];
  return [...parts.flatMap(([, value]) => value ?? []), names && `${names} ${NOT_IN_DATA}`].filter(Boolean).join(' · ');
}

/** One quiet line, never a guess: it names what the data does not give. `whole` when nothing is missing. Null while there is nothing to say. */
export function twinLine(twin: Twin | undefined | null): { words: string; attribution: string | null; whole: boolean } | null {
  if (!twin) return null;
  const attribution = twin.attribution ?? null;
  const seen = known([['number', twin.number], ['type', twin.type], ['off time', twin.offAt && `off ${timeWords(twin.offAt)}`]]);
  const whole = !!(twin.number && twin.type && twin.offAt);
  switch (twin.outcome) {
    case 'found': {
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
    default:
      return { words: ['Real flight not looked up', whyWords[twin.why ?? '']].filter(Boolean).join(': '), attribution, whole: false };
  }
}
