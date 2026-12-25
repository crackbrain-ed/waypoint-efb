import { useState } from 'react';
import { Button } from '../../base/Button.tsx';
import { Dialog } from '../../overlay/Dialog.tsx';
import { inWindow, Opens } from '../Opens.tsx';

const LONG = 'The flight is not at its gate, and the engines run. What was recorded so far stays in the logbook, and the report of this flight is not sent. ';

export const views = ['closed', 'open', 'busy', 'long'];

export default function Scene({ view = 'closed' }: { view?: string }) {
  const [open, setOpen] = useState(false), close = () => setOpen(false);
  return (
    <div style={{ padding: 32 }}>
      <Opens now={view !== 'closed'}><Button kind="quiet" press="example" onPress={() => setOpen(true)}>End flight</Button></Opens>
      {open && (
        <Dialog title="End this flight?" onClose={close} actions={[{ text: 'End flight', press: 'end', danger: true, busy: view === 'busy', onPress: close }, { text: 'Keep flying', press: 'keep', main: true, onPress: close }]}>
          {view === 'long' ? LONG.repeat(12) : 'The booking stays.'}
        </Dialog>
      )}
    </div>
  );
}

export function check(view?: string): string[] {
  if (view === 'closed') return [];
  const wrong = inWindow('.wl-dialog'), box = document.querySelector('.wl-dialog')!.getBoundingClientRect();
  if (Math.abs(box.left + box.right - innerWidth) > 1 || Math.abs(box.top + box.bottom - innerHeight) > 1) wrong.push('it is not in the middle');
  for (const button of document.querySelectorAll('.wl-dialog button')) if (button.getBoundingClientRect().bottom > box.bottom) wrong.push('an answer is out of sight');
  return wrong;
}
