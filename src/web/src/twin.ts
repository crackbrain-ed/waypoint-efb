// The twin line's words, built here from the structured answer (the same convention as debrief.ts).
import type { Twin } from './state.ts';

const MONTHS = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];
export const CANT_TELL = "can't tell";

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

/** One quiet line, never a guess: a part that is not known says "can't tell". Null while there is nothing to say. */
export function twinLine(twin: Twin | undefined | null): { words: string; attribution: string | null } | null {
  if (!twin) return null;
  const attribution = twin.attribution ?? null;
  const number = twin.number ?? CANT_TELL;
  const type = twin.type ?? CANT_TELL;
  const off = twin.offAt ? `off ${timeWords(twin.offAt)}` : `off ${CANT_TELL}`;
  switch (twin.outcome) {
    case 'found': {
      // "today" for an earlier day would be a guess: the date is said instead.
      const when = twin.day && twin.plannedDay && twin.day !== twin.plannedDay ? dayWords(twin.day) : 'today';
      return { words: `Real flight ${when}: ${number} · ${type} · ${off}`, attribution };
    }
    case 'route':
      return twin.seenLive
        ? { words: `Real flight today: ${number} · ${type} · ${off}`, attribution }
        : { words: `Real flight on this route: ${number} · not seen today`, attribution };
    case 'none':
      return { words: 'No real flight on this route today', attribution };
    default:
      return { words: `Real flight: ${CANT_TELL} (${whyWords[twin.why ?? ''] ?? CANT_TELL})`, attribution };
  }
}
