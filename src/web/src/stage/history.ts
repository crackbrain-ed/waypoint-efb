// The history of the network, in words: its offer, what a read found, what was brought in. The network's name comes from the catalogue.
import { dayText, hoursText, monthWord, plural } from '../insights.ts';
import { CHECK_AGAIN } from '../phrases.ts';
import type { HistoryPreview, HistoryState, ImportedView } from '../state.ts';
import { formatTime } from '../wire/format.ts';
import { calledFor, plain, say } from '../wire/names.ts';

/** Without a name "your {network} history" is "your network history": the plain word has an article, and there is no room for one here. */
const told = (sentence: string) => say(calledFor('network') === plain.network ? sentence.replace(/\b(your |my )\{network\}/gi, '$1network') : sentence);

/** A fact of a read or of what was brought in. */
export interface Fact { id: string; label: string; figure: string | null; unit?: string; sign?: string }
const month = (date: string) => `${monthWord(date)} ${date.slice(0, 4)}`;
const factsOf = (first: string, sessions: number, minutes: number, routes: number, since: string | null): Fact[] => [
  { id: 'sessions', label: first, figure: `${sessions}`, unit: first === 'Sessions' ? undefined : sessions === 1 ? 'session' : 'sessions' }, { id: 'hours', label: 'Hours online', figure: hoursText(minutes), unit: 'h' },
  { id: 'routes', label: 'Plans with a route', figure: `${routes}`, unit: 'the last 50' }, since ? { id: 'since', label: 'Since', figure: month(since) } : { id: 'since', label: 'Since', figure: null, sign: told("Not in {network}'s history") },
];

export type HistoryPress = { press: 'hist.read' | 'hist.drop' | 'hist.id'; text: string; preview?: undefined } | { press: 'hist.bring'; text: string; preview: string };
/** A read from its first press to the second. */
export interface ReadStep {
  /** It is being read: the words, how much of it is done where the total is told, and the count, which is not read out at every step. */
  reading?: { text: string; share?: number; count: string };
  lines: string[];
  /** What is missing from the preview, or why there is none. */
  alert?: string;
  /** What the facts are of. */
  caption?: string;
  facts?: Fact[];
  main?: HistoryPress;
  /** The way out of the preview. */
  leave?: HistoryPress;
}

/** What a preview says besides its facts: the last day, the network's own total and what was left out. */
function previewLines(preview: HistoryPreview): string[] {
  if (preview.sessions === 0) return [told('{network} publishes no past sessions for this ID.')];
  const total = preview.pilotHours === null ? told("not in {network}'s history") : `${Math.round(preview.pilotHours)} h`;
  const left = [
    preview.controllers > 0 && plural(preview.controllers, 'controller session'), preview.unfinished > 0 && `${preview.unfinished} not finished`, preview.unreadable > 0 && `${preview.unreadable} not read`,
  ].filter(Boolean).join(', ');
  return [
    [preview.last && `Last session ${dayText(preview.last.slice(0, 10), preview.readAt.slice(0, 10))}.`, told(`{network}'s total for you: ${total}.`)].filter(Boolean).join(' '), left && `Left out: ${left}.`,
    preview.new > 0 ? null : preview.gainRoute > 0 ? `Nothing new, but ${plural(preview.gainRoute, 'session')} ${preview.gainRoute === 1 ? 'gets its' : 'get their'} route.` : 'Nothing new: all of it is already here.',
  ].filter((text) => !!text) as string[];
}

function readOf(now: HistoryState): ReadStep | null {
  const { state, read, total, preview, problem } = now;
  if (state === 'reading') {
    const count = total === null ? plural(read ?? 0, 'session') : `${read ?? 0} of ${plural(total, 'session')}`;
    return { reading: { text: told('Reading your {network} history.'), share: total ? (read ?? 0) / total : undefined, count }, lines: [], main: { press: 'hist.drop', text: 'Stop' } };
  }
  if (state === 'preview' && preview) return {
    lines: previewLines(preview), alert: preview.incomplete ?? undefined, ...(preview.sessions > 0 && { caption: told('Preview: what {network} has'), facts: factsOf('Sessions', preview.sessions, preview.onlineMinutes, preview.withRoute, preview.first) }),
    main: preview.new > 0 || preview.gainRoute > 0 ? { press: 'hist.bring', text: told('Bring in my {network} history'), preview: preview.stamp } : undefined, leave: { press: 'hist.drop', text: 'Not now' },
  };
  if (state === 'failed') return { lines: [], alert: problem ?? told('Your {network} history was not read.'), main: { press: 'hist.read', text: CHECK_AGAIN } };
  return null;
}

export interface Offer extends ReadStep { title: string; body: string }
/** Before anything is brought in. */
export function offerOf(now: HistoryState): Offer {
  const title = 'Start with the flying you have already done', step = readOf(now);
  const body = told('{network} publishes your past sessions. wayPoint can bring them in for hours, airports and the calendar. They are marked imported and never used for landing or fuel notes.');
  if (!now.hasId) return { ...(step ?? { lines: [] }), title, body: `${body} ${told('It needs your {network} ID.')}`, main: { press: 'hist.id', text: 'Settings' } };
  return step ? { title, body, ...step } : { title, body: `${body} Nothing is kept until you bring it in.`, lines: [], main: { press: 'hist.read', text: told('See what {network} has') } };
}

export interface BroughtIn { title: string; lines: string[]; facts: Fact[]; again: HistoryPress; step: ReadStep | null; how: { title: string; measure: { source: string; age: string; method: string; footer: string } } }
/** What was brought in, with a way to read it again. `now` is the core's clock. */
export function broughtIn(view: ImportedView, now: string, state: HistoryState | null): BroughtIn {
  const time = formatTime(view.broughtInAt), date = view.broughtInAt.slice(0, 10), at = date === now.slice(0, 10) ? `at ${time}` : `on ${dayText(date, now.slice(0, 10))} at ${time}`;
  return {
    title: told('Your {network} history is in'),
    lines: [
      `Brought in ${at}. It counts for hours, airports and the calendar, and is marked imported everywhere. It is never used for landing or fuel notes.`,
      ...(view.alsoRecorded === 0 ? [] : [view.alsoRecorded === 1 ? '1 more is a flight wayPoint recorded; it counts there, once.' : `${view.alsoRecorded} more are flights wayPoint recorded; they count there, once.`]),
      ...(view.noRoute === 0 ? [] : [`${plural(view.noRoute, 'session')} ${view.noRoute === 1 ? 'has' : 'have'} no flight plan, so no route. ${view.noRoute === 1 ? 'It counts' : 'They count'} for hours and days, not for airports.`]),
    ],
    facts: factsOf('Imported', view.sessions, view.onlineMinutes, view.withRoute, view.since), again: { press: 'hist.read', text: 'Bring in again' }, step: state && readOf(state),
    how: {
      title: 'Imported history',
      measure: {
        source: told("{network}'s public history for the {network} ID in your {network} connection"), age: `Brought in ${at}`,
        method: `${told('Past sessions as {network} publishes them, with routes from your last 50 flight plans.')} Hours are time connected, not block time. A session that matches a flight wayPoint recorded counts once, as that flight. They match when they overlap by half of either and callsign or route agrees. Where neither agrees, they still match if nothing differs. If that is not clear, the session counts as a flight of its own. A long session that matches one short flight is left out whole. Airports come from the flight plan. Method ${view.method}.`,
        footer: 'Imported history has routes, dates and hours only. It is never used for landing or fuel notes.',
      },
    },
  };
}

/** The question before the history is taken out. It names all that goes: the sessions the page counts as imported, and those of flights wayPoint recorded too, whose flights stay. */
const goes = ({ sessions, alsoRecorded: too }: ImportedView): string => {
  const own = plural(sessions, 'session'), ofFlights = too === 1 ? 'of a flight wayPoint recorded too' : 'of flights wayPoint recorded too';
  return !too ? own : sessions ? `${own}, and ${too} ${ofFlights}` : `${plural(too, 'session')} ${ofFlights}`;
};
export const removal = {
  ask: 'Remove the imported history', keep: 'Keep it', title: 'Remove the imported history?',
  body: (view: ImportedView) => `It takes out everything brought in: ${goes(view)}. The flights wayPoint recorded stay.`,
};
