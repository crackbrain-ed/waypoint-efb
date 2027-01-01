// The presses of the Logbook that belong to no one tab, those of its flights and those of the history. Each other tab has its own file.
import { postBringIn, postDropHistory, postHistoryRead, postRemoveHistory } from '../../answer.ts';
import type { PressRow } from '../rows.ts';

export const logbook = {
  'log.tab': { on: 'Tabs: Insights, Flights, You, Aircraft, Airports, Evenings', does: 'show that part of the Logbook', who: 'all' },
  'log.again': { on: '"Check again" at the flights', does: 'read them again', who: 'all' },
  'log.start': { on: '"Start a flight"', does: 'open Fly', who: 'all' },
  'log.pick': { on: 'A landing in the chart', does: 'choose it; a second press opens the page of its flight', who: 'all' },
  'log.landing': { on: '"Open this flight" under the chart', does: 'open the page of the chosen one', who: 'all' },
  'log.copy': { on: '"Copy as CSV"', does: "put the pilot's own numbers of all flights on the clipboard", who: 'all' },
  'log.older': { on: '"Show more" under the flights', does: 'show 60 more of them', who: 'all' },
  'log.open': { on: 'A flight row', does: 'open its page; on Fly its debrief', who: 'all' },
  'log.measured': { on: '"How measured"', does: 'say where the figures come from', who: 'all' },
  'log.more': { on: '"Show more"', does: 'show 50 more of the imported flights', who: 'all' },
  'hist.id': { on: '"Settings", where the history needs an ID', does: "open the network's place in Settings", who: 'all' },
  'hist.read': { on: '"See what" the network has, "Bring in again", "Check again"', does: "read the network's history", who: 'all', works: 'act.history', send: () => postHistoryRead() },
  'hist.bring': { on: '"Bring in" the history', does: 'bring in the preview that was shown', who: 'all', works: 'act.backup', send: ({ preview }: { preview: string }) => postBringIn(preview) },
  'hist.drop': { on: '"Not now", "Stop"', does: 'put the preview away, or end the read', who: 'all', send: () => postDropHistory() },
  'hist.ask': { on: '"Remove the imported history"', does: 'ask first', who: 'all' },
  'hist.keep': { on: '"Keep it" in the dialog', does: 'close the question', who: 'all' },
  'hist.remove': { on: '"Remove the imported history" in its dialog', does: 'remove it', who: 'all', send: () => postRemoveHistory() },
} as const satisfies Record<string, PressRow>;
