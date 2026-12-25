// The Logbook's own settings: the backups, how they stand, and where the history of the network is brought in.
import type { BackupNotice, Snapshot } from '../state.ts';
import { formatTime, shortDate } from '../wire/format.ts';
import { say } from '../wire/names.ts';
import { backup, live } from '../wire/select.ts';
import { pcRow, switchRow, unreadRow, type RowPress, type SettingRow, type Where } from './settings.ts';

export type BackupView = Parameters<typeof backup.on>[0];
const LABEL = 'Back up after every completed flight', KEY = 'backup-on';

const when = (at: string) => `${shortDate(at)}, ${formatTime(at)}`;
export function stands(view: BackupView): string {
  const last = backup.last(view);
  if (!last) return backup.on(view) ? 'The first copy is made after your next completed flight.' : 'No copy yet.';
  return `Last copy ${when(last)}, ${view.kept} kept.`;
}

const whys: Record<NonNullable<BackupNotice['why']>, string> = {
  noRoom: 'The disk has too little free space. Your flights are safe in the main file.',
  cantWrite: 'wayPoint could not write the copy. Your flights are safe in the main file.',
  // The main file may be what is damaged: nothing is promised of it.
  notWhole: 'The copy did not pass its check and was not kept. Your earlier backups stay.',
};
/** What a notice says, without its presses. */
export function noticeWords(n: BackupNotice): { title: string; body: string } {
  const held = n.at ? `${when(n.at)}, with ${n.flights} ${n.flights === 1 ? 'flight' : 'flights'}` : '';
  switch (n.state) {
    case 'failed': return { title: `The backup after ${n.flight || 'your last flight'} could not be made.`, body: whys[n.why ?? 'cantWrite'] };
    case 'damaged': return { title: "wayPoint can't read your flights file.", body: `Nothing is being saved. The newest good backup is from ${held}.` };
    case 'replacing': return { title: 'wayPoint is putting your backup in place.', body: `It is from ${held}. The damaged file is kept.` };
    case 'stuck': return { title: 'Your flights file could not be put back.', body: `Nothing was deleted: it is in wayPoint's data folder as ${n.file}. Rename it back to waypoint.sqlite while wayPoint is closed.` };
    case 'beside': return { title: 'wayPoint started a new flights file.', body: `The old one was missing. A damaged one is still in wayPoint's data folder as ${n.file}.` };
  }
}

export interface BackupTold { view: BackupView | null; why: string | null; where: Where; /** How many flights the backup that was put in place has brought back. */ back: number | null }
const NOTICE = 'backup-notice';
function noticeRow(n: BackupNotice, pc: boolean): SettingRow {
  const { title, body } = noticeWords(n), button = (press: string, text: string, args = {}): RowPress => ({ press, args, text });
  const does = n.state === 'failed' ? [button('set.backup.again', 'Try again'), button('set.backup.leave', 'Not now')]
    : n.state === 'damaged' ? [button('set.backup.use', 'Use it', { at: n.at, flights: n.flights }), button('set.backup.leave', 'Leave it')]
      : n.state === 'beside' ? [button('set.backup.leave', 'OK')] : [];
  const [main, other] = pc ? does : [];
  return { key: NOTICE, label: title, note: body, ...(main && { control: { kind: 'button', quiet: true, ...main } }), ...(other && { links: [other] }), ...(!pc && does.length > 1 && { more: 'Answer on the PC.' }) };
}

export function backupRows({ view, why, where, back }: BackupTold): SettingRow[] {
  const history: SettingRow = { key: 'history', label: say('Bring in my {network} history'), note: 'This is done in the Logbook, under Flights.', control: { kind: 'button', press: 'set.toLogbook', args: {}, text: 'Open the Logbook' } };
  if (where === 'tablet') return [pcRow(KEY, 'Backups of your logbook'), history];
  if (!view) return [unreadRow(KEY, LABEL, why, 'set.backup.read'), history];
  const pc = where === 'pc', { state, notice } = view, rows = [switchRow({ key: KEY, label: LABEL, note: stands(view), on: backup.on(view), press: 'set.backup.on', mayPress: pc })];
  if (state !== 'idle') rows.push({ key: 'backup-work', label: state === 'making' ? 'wayPoint is making a copy now.' : 'wayPoint makes the next copy once your flight has ended.' });
  else if (notice) rows.push(noticeRow(notice, pc));
  if (back !== null) rows.push({ key: 'backup-back', label: 'Your flights are back', note: `${back} from the backup. The damaged file is kept.` });
  if (view.upgrade) rows.push({ key: 'backup-upgrade', label: 'Copy from before an upgrade', state: 'Kept' });
  rows.push({ key: 'backup-folder', label: 'A backup holds the same as your logbook', note: 'It stays on this PC and is never sent.', ...(pc && { control: { kind: 'button', press: 'set.backup.folder', args: {}, text: 'Open the folder', name: 'Open the folder of the backups' } }) });
  return [...rows, history];
}

/** Changes when the core says something new of the backups. */
export function noticeKey(s: Snapshot): string {
  const n = live.backupNotice(s);
  return n ? [n.state, n.why, n.flight].join() : '';
}
