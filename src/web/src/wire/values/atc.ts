// ATC, and a time away from the network.
import type { ValueRow } from '../rows.ts';

const UNSEEN = { sign: "Can't see ATC" } as const;
const SPANS = [{ source: 'AtcAhead.spans', task: 'C1' }] as const;

export const atc = {
  'atc.here': {
    shows: 'The station here and its frequency', reads: ['live.atc', 'live.atcHere', 'live.atcUnplaced', 'live.atcWhy', 'live.stationsFrom', 'live.stationsTo', 'live.onlineReadAt'],
    shape: ['openLeg.atcBox', 'stage/atc.ts'], missing: UNSEEN, stale: UNSEEN, pace: '15 s', until: 'E3',
  },
  'atc.next': { shows: 'The next station, its frequency, and in how many minutes', reads: ['live.atcNext'], shape: ['openLeg.atcBox', 'stage/atc.ts'], missing: 'hide', stale: { says: 'hidden' }, pace: '15 s', until: 'E3' },
  'atc.line': { shows: 'ATC on the line ahead', reads: ['live.atc'], shape: ['stage/sectors.ts'], missing: { says: 'the look of not known' }, stale: { says: 'the look of not known' }, pace: '15 s', newInCore: SPANS, until: 'E3' },
  'atc.mark': { shows: 'The mark where the next sector starts', reads: [], shape: ['stage/sectors.ts', 'stage/atc.ts'], missing: { says: 'no mark' }, stale: { says: 'no mark' }, pace: '15 s', newInCore: SPANS, until: 'E3' },
  'atc.row': { shows: 'The frequency in its own row, on a small screen', reads: ['live.atcHere', 'live.atcNext'], shape: ['openLeg.atcBox'], missing: UNSEEN, stale: UNSEEN, pace: '15 s', until: 'E3' },
  'atc.calls': { shows: 'A controller who wants to talk, and the messages', reads: ['live.messages', 'live.alerts'], shape: ['AtcCard.AtcCard'], missing: 'never', pace: 'step', until: 'E3' },
  'atc.lost': { shows: 'The connection to the network is lost', reads: ['live.offSince', 'live.awayUnasked'], shape: ['away.awayBar'], missing: 'never', pace: 'step', until: 'E3' },

  'away.step': { shows: 'The sentence, tone and buttons of the step', reads: ['live.away', 'live.awayStep', 'live.awayLine'], shape: ['away.awayBar', 'askPlace.awayPlace', 'stage/away.ts'], missing: { says: "the core's own line" }, pace: 'step', until: 'E5' },
  'away.need': { shows: 'In how many minutes to be back', reads: [], shape: ['stage/away.ts'], missing: 'hide', stale: { says: 'hidden' }, pace: 'snap', newInCore: [{ source: 'AwayView.backBy', task: 'C3' }], until: 'E5' },
  'away.natc': { shows: 'The next ATC in so many minutes', reads: ['live.atcNext', 'live.awayOnline'], shape: ['stage/away.ts'], missing: 'hide', stale: { says: 'hidden' }, pace: '15 s', until: 'E5' },
  'away.gone': { shows: 'How long away', reads: ['live.awaySince', 'live.awaySinceUnknown', 'live.now'], shape: ['wire/format.ts'], missing: 'hide', pace: 'snap', until: 'E5' },
  'away.taken': { shows: 'Someone else is online with the callsign', reads: ['live.awayStep', 'live.awayCallsign', 'live.awayObserver'], shape: ['away.awayBar'], missing: 'never', pace: 'step', until: 'E5' },
  'away.squawk': { shows: 'Squawk on return', reads: ['live.awaySquawk'], shape: ['text'], missing: { sign: 'Squawk: ask ATC' }, pace: 'step', until: 'E5' },
  'away.stretch': { shows: 'The offline stretch on the line', reads: ['live.awaySince'], shape: ['stage/linePlace.ts'], missing: { says: 'not drawn' }, pace: 'step', newInCore: [{ source: 'Debrief.aways', task: 'C3' }], until: 'E5' },
} as const satisfies Record<string, ValueRow>;
