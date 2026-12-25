// What a notice about a backup says, for the page of today and the new one.
import type { BackupNotice } from './state.ts';
import { formatTime, shortDate } from './viewModel.ts';

const safe = 'Your flights are safe in the main file.';
const whys = {
  noRoom: `The disk has too little free space. ${safe}`,
  cantWrite: `wayPoint could not write the copy. ${safe}`,
  // The main file may be what is damaged: nothing is promised of it.
  notWhole: 'The copy did not pass its check and was not kept. Your earlier backups stay.',
};
export const backupWhen = (at: string) => `${shortDate(at)}, ${formatTime(at)}`;

/** What a notice says, without its buttons. */
export function backupWords(n: BackupNotice): { title: string; body: string } {
  const held = n.at ? `${backupWhen(n.at)}, with ${n.flights} ${n.flights === 1 ? 'flight' : 'flights'}` : '';
  switch (n.state) {
    case 'failed': return { title: `The backup after ${n.flight || 'your last flight'} could not be made.`, body: whys[n.why ?? 'cantWrite'] };
    case 'damaged': return { title: "wayPoint can't read your flights file.", body: `Nothing is being saved. The newest good backup is from ${held}.` };
    case 'replacing': return { title: 'wayPoint is putting your backup in place.', body: `It is from ${held}. The damaged file is kept.` };
    case 'stuck': return { title: 'Your flights file could not be put back.', body: `Nothing was deleted: it is in wayPoint's data folder as ${n.file}. Rename it back to waypoint.sqlite while wayPoint is closed.` };
    case 'beside': return { title: 'wayPoint started a new flights file.', body: `The old one was missing. A damaged one is still in wayPoint's data folder as ${n.file}.` };
  }
}
