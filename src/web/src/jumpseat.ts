// The words and the presses of the jumpseat, for every state the core tells (WayPoint.Core/Booking/JumpseatSteps.cs).
import { noticesFirst, OPEN_NOTICES, TRY_AGAIN } from './phrases.ts';
import { readingWords } from './reading.ts';
import type { JumpseatAt, JumpseatView } from './state.ts';

/** `show` is wayPoint's window at work, `look` opens vAMSYS for the pilot. */
export type JumpseatPress = 'jumpseat' | 'another' | 'read' | 'look' | 'show' | 'notThrough';
/** What is said, the codes between asterisks; and what can be pressed, the filled one first. */
export interface JumpseatSays {
  words: string;
  /** Said after them as it came, never read for codes. */
  as?: string;
  /** wayPoint is at it: the words stand beside the ring. */
  reads?: boolean;
  presses: { does: JumpseatPress; words: string }[];
}

export const read = { does: 'read', words: 'Check vAMSYS again' } as const;
const look = { does: 'look', words: 'Look at vAMSYS' } as const;

/** While one of these stands the offer of the row may stand beside it. */
export const jumpseatOver = (view: JumpseatView | undefined) => !view || ['done', 'alreadyThere', 'elsewhere', 'otherAirline', 'openedAnew'].includes(view.at);

/**
 * @param here Where vAMSYS has the pilot, as read last.
 * @param again The button of a jumpseat that stands beside it.
 */
export function jumpseatSays(view: JumpseatView, here: string | null, airline: string, now: string, again?: string): JumpseatSays {
  const to = `*${view.icao}*`;
  // wayPoint's own limit: the press comes back with its time.
  const may = !view.until || Date.parse(now) >= Date.parse(view.until);
  const jumpseat = may ? [{ does: 'jumpseat' as const, words: `Jumpseat to ${view.icao}` }] : [];
  const anew = { does: 'jumpseat' as const, words: TRY_AGAIN };
  const states: Record<JumpseatAt, JumpseatSays> = {
    working: { words: readingWords('jumpseat', to), reads: true, presses: [{ does: 'show', words: 'Show the window' }] },
    signedOut: { words: "You're signed out of vAMSYS. Once you sign in, wayPoint reads your flights again.", presses: [{ does: 'show', words: 'Sign in to vAMSYS' }] },
    robotCheck: { words: 'vAMSYS asks whether you are a person. Answer it in the window; wayPoint goes on by itself.', presses: [{ does: 'show', words: 'Open the window' }] },
    noticesFirst: { words: noticesFirst(view.notices), presses: [{ does: 'show', words: OPEN_NOTICES }] },
    chooseAirline: { words: 'vAMSYS asks which airline.', presses: [{ does: 'show', words: 'Choose the airline' }] },
    reading: { words: readingWords('whereabouts'), reads: true, presses: [] },
    noAnswer: { words: `wayPoint pressed Submit, but vAMSYS didn't answer. ${readingWords('whereabouts')}`, reads: true, presses: [] },
    done: { words: `vAMSYS has you at ${to} now.`, presses: [] },
    notDone: { words: `${here ? `vAMSYS still has you at *${here}*.` : `vAMSYS does not have you at ${to}.`} The jumpseat did not go through.`, presses: [...jumpseat, look] },
    refused: { words: view.says ? 'vAMSYS says: ' : 'vAMSYS did not take the jumpseat.', as: view.says, presses: [...jumpseat, look, read, { does: 'another', words: 'Another airport' }] },
    unknown: {
      words: `wayPoint pressed Submit but could not read where vAMSYS has you now. It will not press again before it knows.`,
      as: view.says && ` ${view.says}`, presses: [read, look],
    },
    noAirport: { words: 'vAMSYS does not say where you are. Look there before you jumpseat again.', presses: [look, { does: 'notThrough', words: 'It did not go through' }] },
    otherAirline: { words: "vAMSYS is at another airline, or wayPoint doesn't know which. wayPoint pressed nothing and reads your flights again.", presses: [look] },
    openedAnew: { words: `vAMSYS was opened anew, so wayPoint pressed nothing.${again ? ` Press ${again} again.` : ''}`, presses: [] },
    elsewhere: { words: '', as: view.says, presses: [] },
    alreadyThere: { words: `vAMSYS has you at ${to} already.`, presses: [] },
    notOffered: { words: `wayPoint did not find ${to} in vAMSYS's list of airports for a jumpseat.`, presses: [{ does: 'another', words: 'Another airport' }, { does: 'look', words: 'Open vAMSYS' }] },
    several: { words: `vAMSYS shows more than one ${to}. Choose it in the window, then press Submit there.`, presses: [look, read] },
    bookingOpen: { words: 'You have a booking open in vAMSYS, so it offers no jumpseat. Finish that flight first, then press Check vAMSYS again.', presses: [read, look] },
    noButton: { words: `vAMSYS shows no Jumpseat button. ${airline} may not offer jumpseats.`, presses: [read, look] },
    unknownPage: { words: "wayPoint doesn't know this page of vAMSYS, so it pressed nothing. Jumpseat in the window yourself, then press Check vAMSYS again.", presses: [look, read] },
    notPressed: { words: 'wayPoint could not make the press in vAMSYS. Nothing was pressed.', presses: [anew, look] },
    notLoaded: { words: "vAMSYS didn't answer, so wayPoint pressed nothing.", presses: [anew] },
    notSaved: { words: "wayPoint can't save this jumpseat, so it pressed nothing.", presses: [anew] },
    limited: { words: '', as: view.says, presses: jumpseat },
    // Reading needs the same window, and opening vAMSYS goes to the browser then.
    noWindow: { words: "wayPoint can't open its own window on this PC. Jumpseat on vAMSYS in your browser, then press Check vAMSYS again.", presses: [look, read] },
  };
  return states[view.at];
}

/** What the row under "has you at" holds besides the airport: the offer, the field and its press, and why the aircraft's airport is not known. */
export interface HereRow {
  /** Where the aircraft stands in the running sim, when that is not where vAMSYS has the pilot: warned of, and offered by name. */
  offer: { icao: string; source: 'sim' } | null;
  /** The field to type the airport in, open. */
  field: boolean;
  /** The quiet press that opens and shuts the field. */
  opener: 'Another airport' | 'Jumpseat to another airport' | null;
  /** Said in the open field when wayPoint can't tell where the aircraft is. */
  cantTell: string | null;
  /** Where the logbook's last flight landed, said quietly as a hint: never warned of, never offered. */
  landed: string | null;
}

/**
 * @param ready The flights are read with an airport, no booking is open and no jumpseat is under way.
 * @param unsure The flights are read without an airport, or with a booking open.
 * @param live Where the aircraft stands in the running sim (simAirport): a position saved from an earlier session is no position.
 * @param near Every airport near the aircraft in the running sim (simNear): several are not guessed between.
 * @param simFlight The running sim has a flight loaded and is not in its menu: it alone tells where the aircraft is.
 * @param landed Where the logbook's last flight landed.
 * @param opened The pilot pressed the opener, or Another airport after a jumpseat that did not go.
 * @param after Where the last jumpseat ended, if one stands.
 */
export function hereRow({ ready, unsure, here, live, near = [], simFlight = false, landed, opened, simOff, after }: {
  ready: boolean; unsure: boolean; here: string | null; live: string | null; near?: string[]; simFlight?: boolean; landed: string | null;
  opened: boolean; simOff: boolean; after: JumpseatAt | null;
}): HereRow {
  // Only the running sim tells where the aircraft is: neither a saved position nor the last landing is offered.
  // vAMSYS's airport among those near the aircraft: it is there, whichever of them it stands at.
  const there = here !== null && (live === here || near.includes(here));
  const offer = ready && live && !there ? { icao: live, source: 'sim' as const } : null;
  const field = (ready && opened) || (opened && !unsure && (after === 'notOffered' || after === 'refused'));
  const opener = offer ? 'Another airport' : ready && !live ? 'Jumpseat to another airport' : null;
  const cantTell = field && !live ? (simOff ? 'MSFS is not running yet.' : "wayPoint doesn't know where your aircraft stands.") : null;
  // While the sim has a flight loaded, the last landing is not even a hint.
  return { offer, field, opener, cantTell, landed: ready && !live && !simFlight && landed && landed !== here ? landed : null };
}
