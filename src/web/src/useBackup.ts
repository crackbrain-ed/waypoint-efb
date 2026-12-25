import { createContext, useContext, useEffect, useRef, useState } from 'react';
import { backupCalls, type BackupCalls, type CoreError } from './answer.ts';
import { LockContext } from './components/LockButton.tsx';
import { backupWords } from './backupWords.ts';
import type { BackupNotice } from './state.ts';
import { ToastContext } from './useToast.ts';
import type { BannerText } from './viewModel.ts';

/** A test gives its own. */
export const BackupContext = createContext<BackupCalls>(backupCalls);

/** The presses on a notice, and what the core said if it refused one. One press at a time. */
export function useBackupPresses(notice: BackupNotice | null | undefined) {
  const calls = useContext(BackupContext);
  const toast = useContext(ToastContext);
  const [refused, setRefused] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const pressing = useRef(false);
  const press = (call: () => Promise<unknown>, done?: () => void) => {
    if (pressing.current) return;
    pressing.current = true;
    setBusy(true);
    setRefused(null);
    call().then(done, (e: CoreError) => { if (e.code !== 'locked') setRefused(e.message); })
      .finally(() => { pressing.current = false; setBusy(false); });
  };
  // A refusal goes with its notice.
  useEffect(() => { if (!notice) setRefused(null); }, [notice]);
  return {
    refused, busy,
    again: () => press(calls.again),
    leave: () => press(calls.leave),
    use: () => {
      if (!notice?.at) return;
      const { at, flights } = notice;
      press(() => calls.use(at), () => toast({ title: 'Your flights are back', body: `${flights} from the backup. The damaged file is kept.`, icon: 'logbook' }));
    },
  };
}

/** The line on every page but the flight's own. A phone reads it; the presses are the PC's. */
export function useBackupLine(notice: BackupNotice | null | undefined): BannerText[] {
  const onDevice = useContext(LockContext).here === 'device';
  const { refused, again, leave, use } = useBackupPresses(notice);
  if (!notice) return [];
  const { title, body } = backupWords(notice);
  const asks = notice.state === 'failed' || notice.state === 'damaged';
  const line: BannerText = { id: 'backup', tone: 'needs-you', icon: 'needs-you', title, body: [refused, body, asks && onDevice ? 'Answer on the PC.' : null].filter(Boolean).join(' ') };
  if (notice.state === 'beside' && !onDevice) return [{ ...line, action: { label: 'OK', run: leave } }];
  if (!asks || onDevice) return [line];
  return [notice.state === 'failed'
    ? { ...line, action: { label: 'Try again', run: again }, second: { label: 'Not now', run: leave } }
    : { ...line, action: { label: 'Use it', run: use, primary: true }, second: { label: 'Leave it', run: leave } }];
}
