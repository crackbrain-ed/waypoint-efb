import { useContext, useState } from 'react';
import { postUpdate } from './answer.ts';
import { wordsOf } from './components/PinFields.tsx';
import { LockContext } from './components/LockButton.tsx';
import { useOpenPage } from './components/OnThePc.tsx';
import type { Snapshot } from './state.ts';
import { DOWNLOAD, updateWords } from './update.ts';
import type { BannerText } from './viewModel.ts';

/** The one prompt that a newer wayPoint is out, on Fly. None during a flight, after Later, or on a phone: the PC is what is updated. */
export function useUpdatePrompt({ update, flight }: Snapshot, press: typeof postUpdate = postUpdate): BannerText[] {
  const { here } = useContext(LockContext);
  const [error, setError] = useState<string | null>(null);
  const openPage = __TABLET__ ? useOpenPage() : null;
  if (!update || flight || here === 'device') return [];
  if (update.state === 'installing') {
    return [{ tone: 'info', icon: 'refresh', title: `Getting wayPoint ${update.version}`, body: 'It closes and starts again by itself.' }];
  }
  if (update.state !== 'newer' || !update.prompt) return [];
  const go = (what: 'later' | 'install') => void press(what).then(() => setError(null), (e) => setError(wordsOf(e)));
  const { title, body } = updateWords(update);
  return [{
    tone: 'info', icon: 'info', title, body: error ?? body,
    action: update.inApp ? { label: 'Update and restart', run: () => go('install'), primary: true }
      : { label: 'Open the download page', run: __TABLET__ ? () => void openPage!(['download']) : () => void window.open(DOWNLOAD, '_blank', 'noreferrer'), primary: true },
    second: { label: 'Later', run: () => go('later') },
  }];
}
