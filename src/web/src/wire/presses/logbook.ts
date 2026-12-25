// The presses of the Logbook that belong to no one tab, those of its flights and those of the history. Each other tab has its own file.
import { postBringIn, postDropHistory, postHistoryRead, postRemoveHistory } from '../../answer.ts';
import type { PressRow } from '../rows.ts';

export const logbook = {
  'log.tab': { on: 'Tabs: Insights, Flights, You, Aircraft, Airports, Evenings', does: 'show that part of the Logbook', who: 'all' },
  'log.again': { on: '"Try again" at the flights', does: 'read them again', who: 'all' },
  'log.start': { on: '"No flights yet. Start one."', does: 'open Fly', who: 'all' },
  'log.pick': { on: 'A landing on the line', does: 'choose it; a second press opens its debrief', who: 'all' },
  'log.open': { on: 'A flight row', does: 'open its debrief, which reads itself', who: 'all' },
  'log.measured': { on: '"How measured"', does: 'say where the figures come from', who: 'all' },
  'log.more': { on: '"Show more"', does: 'show 50 more of the imported flights', who: 'all' },
  'hist.id': { on: '"Settings", where the history needs an ID', does: "open the network's place in Settings", who: 'all' },
  'hist.read': { on: '"See what" the network has, "Bring in again", "Try again"', does: "read the network's history", who: 'all', works: 'act.history', send: () => postHistoryRead() },
  'hist.bring': { on: '"Bring in" the history', does: 'bring in the preview that was shown', who: 'all', works: 'act.backup', send: ({ preview }: { preview: string }) => postBringIn(preview) },
  'hist.drop': { on: '"Not now", "Stop"', does: 'put the preview away, or end the read', who: 'all', send: () => postDropHistory() },
  'hist.ask': { on: '"Remove the imported history"', does: 'ask first', who: 'all' },
  'hist.keep': { on: '"Keep it" in the dialog', does: 'close the question', who: 'all' },
  'hist.remove': { on: '"Remove the imported history" in its dialog', does: 'remove it', who: 'all', send: () => postRemoveHistory() },
} as const satisfies Record<string, PressRow>;
