// ATC, and a time away from the network.
import type { ValueRow } from '../rows.ts';

const UNREAD = { sign: 'No connection to {network}' } as const;

export const atc = {
  'atc.here': {
    shows: 'The station here and its frequency', reads: ['live.atc', 'live.atcHere', 'live.atcSpans', 'live.atcUnplaced', 'live.atcWhy', 'live.stationsFrom', 'live.stationsTo', 'live.onlineReadAt'],
    shape: ['stage/atc.ts'], missing: UNREAD, stale: { says: 'hidden' }, pace: '15 s',
  },
  'atc.next': { shows: 'The next station, its frequency, and in how many minutes', reads: ['live.atcNext'], shape: ['stage/atc.ts'], missing: 'hide', stale: { says: 'hidden' }, pace: '15 s' },
  'atc.none': {
    shows: 'That nobody is listed, or that it is not read, with why and when it was read', reads: ['live.online', 'live.onlineReadAt', 'live.atc', 'live.stationsFrom', 'live.stationsTo'],
    shape: ['stage/atc.ts'], missing: 'never', pace: '15 s',
  },
  'atc.line': { shows: 'ATC on the line ahead', reads: ['live.atc', 'live.atcSpans', 'live.onlineReadAt'], shape: ['stage/sectors.ts'], missing: { says: 'the look of not known' }, stale: { says: 'the look of not known' }, pace: '15 s' },
  'atc.mark': { shows: 'The mark where the next sector starts', reads: ['live.atcSpans', 'live.onlineReadAt'], shape: ['stage/sectors.ts', 'stage/atc.ts'], missing: { says: 'no mark' }, stale: { says: 'no mark' }, pace: '15 s' },
  'atc.row': { shows: 'The frequency in its own row, on a small screen', reads: ['live.atcHere', 'live.atcNext'], shape: ['stage/atc.ts'], missing: UNREAD, stale: { says: 'hidden' }, pace: '15 s' },
  'atc.calls': { shows: 'A controller who wants to talk, and the messages', reads: ['live.messages', 'live.alerts'], shape: ['stage/atc.ts'], missing: 'never', pace: 'step' },
  'atc.lost': { shows: 'The connection to the network is lost', reads: ['live.offSince', 'live.awayUnasked', 'live.away'], shape: ['stage/dropped.ts'], missing: 'never', pace: 'step' },

  'away.step': { shows: 'The sentence, tone and buttons of the step', reads: ['live.away', 'live.awayStep', 'live.awayLine', 'live.awayOnline', 'live.networkWhy'], shape: ['stage/away.ts'], missing: { says: "the core's own line" }, pace: 'step' },
  'away.need': { shows: 'In how many minutes to be back', reads: ['live.awayBackBy', 'live.now'], shape: ['stage/away.ts'], missing: 'hide', stale: { says: 'hidden' }, pace: 'snap' },
  'away.natc': { shows: 'The next ATC in so many minutes', reads: ['live.atcNext', 'live.awayBackBy'], shape: ['stage/away.ts'], missing: 'hide', stale: { says: 'hidden' }, pace: '15 s' },
  'away.gone': { shows: 'How long away', reads: ['live.awaySince', 'live.awaySinceUnknown', 'live.now'], shape: ['wire/format.ts'], missing: 'hide', pace: 'snap' },
  'away.taken': { shows: 'Someone else is online with the callsign', reads: ['live.awayStep', 'live.awayCallsign', 'live.awayObserver'], shape: ['stage/away.ts'], missing: 'never', pace: 'step' },
  'away.squawk': { shows: 'Squawk on return', reads: ['live.awaySquawk'], shape: ['stage/away.ts'], missing: { sign: 'Squawk: ask ATC' }, pace: 'step' },
  'away.stretch': { shows: 'The offline stretch on the line', reads: ['live.awayStretches', 'debrief.aways'], shape: ['stage/offline.ts'], missing: { says: 'not drawn' }, pace: 'step' },
} as const satisfies Record<string, ValueRow>;
