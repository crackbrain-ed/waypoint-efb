// The presses of the other groups of Settings that change nothing: what they read, open and close. What they change is in pages.ts.
import { backupCalls, notifyCalls, resetCalls, tabletCalls } from '../../answer.ts';
import type { PcPage } from '../../onThePc.ts';
import type { Session } from '../../session.ts';
import type { PressRow } from '../rows.ts';

/** The one that is asked again tells the newer answer from the older one. */
interface Turn { turn: number }
const asked = { newest: true, each: ({ turn }: Turn) => String(turn) } as const;

export const settings = {
  'set.phone.read': { ...asked, on: '"Read again" at the phone', does: 'read how the phone stands', who: 'all', send: (_: Turn, session: Session) => session.phone.get() },
  'set.pin.read': { ...asked, on: '"Read again" at the PIN', does: 'read whether there is a PIN', who: 'all', send: (_: Turn, session: Session) => session.pin.get() },
  'set.backup.read': { ...asked, on: '"Read again" at the backup', does: 'read how the backups stand', who: 'all', send: (_: Turn) => backupCalls.get() },
  'set.tablet.read': { ...asked, on: "\"Read again\" at the sim's tablet", does: 'read how the app for it stands', who: 'pc', send: (_: Turn) => tabletCalls.get() },
  'set.notify.read': { ...asked, on: '"Read again" at "Where"', does: 'read whether MSFS can show one now', who: 'pc', send: (_: Turn) => notifyCalls.sim() },
  'set.reset.read': { ...asked, on: '"Read again" at the reset', does: 'read what a reset takes', who: 'pc', send: (_: Turn) => resetCalls.get() },

  'set.section': { on: 'A section in the list of Settings', does: 'show it', who: 'all' },
  'set.sections': { on: 'The arrow beside the name of a section, where the list has no room beside it', does: 'go back to the list', who: 'all' },

  'set.notify.samples': { on: '"Show" at how they look in Windows', does: 'open the four samples, or close them', who: 'all' },
  'set.pin.open': { on: '"Set", "Change", "Remove" at the PIN; "Set PIN and turn on" at the phone', does: 'open its fields under the row, or close them and forget what was typed', who: 'pc' },
  'set.copy': { on: '"Copy" at the address and at the command', does: 'copy it', who: 'all' },
  'set.reset.open': { on: '"Reset", "Erase"', does: 'open the question', who: 'pc' },
  'set.reset.keep': { on: '"Keep everything"', does: 'close the question', who: 'pc' },
  'set.reset.copy': { on: 'Switch "Save a copy first"', does: 'with a copy or without', who: 'pc', kind: 'switch' },
  'set.toLogbook': { on: '"Open the Logbook" at the history', does: 'open the Logbook', who: 'all' },
  'set.page': { on: 'The links at the end', does: "open wayPoint's own pages and those of its data, outside wayPoint", who: 'all', opens: 'yes', leads: ({ page }: { page: PcPage }) => page },
} as const satisfies Record<string, PressRow>;
