// "Add an app": what is installed, what runs now, or a file picked in Windows. An app goes back by the id the core gave it: the page never
// names a file.
import { useCallback, useEffect, useId, useRef, useState } from 'react';
import { CHECK_AGAIN, UNANSWERED } from '../../phrases.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { AppRows } from '../../ui/data/AppRows.tsx';
import { tabId, Tabs } from '../../ui/form/Tabs.tsx';
import { Dialog } from '../../ui/overlay/Dialog.tsx';
import type { Actions, Outcome } from '../../wire/actions.ts';

interface Found { id: string; name: string }
type From = 'installed' | 'running' | 'browse';
const ways: { id: From; text: string }[] = [{ id: 'installed', text: 'Installed' }, { id: 'running', text: 'Running now' }, { id: 'browse', text: 'Browse' }];
const wordsOf = (out: Outcome<unknown>) => (out.end === 'refused' ? out.says : out.end === 'lost' ? UNANSWERED : null);

export function AddApp({ actions, onPick, onClose }: { actions: Actions; onPick: (app: Found) => void; onClose: () => void }) {
  const [from, setFrom] = useState<From>('installed'), [list, setList] = useState<readonly Found[] | null>(null), [wrong, setWrong] = useState<string | null>(null), [browsing, setBrowsing] = useState(false);
  // An answer for a tab that was left, or for a closed dialog, is dropped.
  const look = useRef(0), panel = useId();
  useEffect(() => () => { look.current++; }, []);
  const read = useCallback(() => {
    const mine = ++look.current;
    setList(null);
    setWrong(null);
    if (from === 'browse') return;
    void actions.press('flows.add.list', { from }).then((out) => {
      if (mine !== look.current) return;
      if (out.end === 'done') setList(out.answer.apps);
      else setWrong(wordsOf(out));
    });
  }, [from, actions]);
  useEffect(read, [read]);
  const browse = async () => {
    const mine = ++look.current;
    setBrowsing(true);
    setWrong(null);
    const out = await actions.press('flows.add.browse');
    if (mine !== look.current) return;
    setBrowsing(false);
    if (out.end === 'done') { if (out.answer.app) onPick(out.answer.app); } else setWrong(wordsOf(out));
  };
  return (
    <Dialog title="Add an app" onClose={onClose} actions={[{ text: 'Cancel', press: 'flows.add.close', onPress: onClose }]}>
      <Tabs tabs={ways} value={from} label="Where to look" panel={panel} press="flows.add.tab" onPick={(id) => { setBrowsing(false); setFrom(id as From); }} />
      <div className="wl-page-flows__found" id={panel} role="tabpanel" aria-labelledby={tabId(panel, from)}>
        {wrong && <Sentence tone="failed" icon="failed">{wrong}</Sentence>}
        {wrong && from !== 'browse' && <Button kind="quiet" press="flows.add.list" onPress={read}>{CHECK_AGAIN}</Button>}
        {from === 'browse' ? (
          <>
            <p>The file window of Windows opens on the PC. Choose the .exe file of the app.</p>
            <Button kind="quiet" press="flows.add.browse" busy={browsing} onPress={() => void browse()}>Open the file window</Button>
          </>
        ) : list === null ? !wrong && <Sentence tone="working" icon="search">Reading the apps on this PC.</Sentence>
          : list.length === 0 ? <p>Nothing found here.</p>
          : <div className="wl-page-flows__apps"><AppRows press="flows.app.on" switchName={(name) => name} onSwitch={() => {}}
            apps={list.map((app) => ({ id: app.id, icon: app.id, name: app.name, on: false, link: { text: 'Add', name: `Add ${app.name}`, press: 'flows.app.on', onPress: () => onPick(app) } }))} /></div>}
      </div>
    </Dialog>
  );
}
