import { useState } from 'react';
import { Button } from '../../base/Button.tsx';
import { ResetAsk } from '../../overlay/ResetAsk.tsx';
import { Opens } from '../Opens.tsx';
import { check as inTheMiddle } from './Dialog.tsx';

const lists = [
  { title: 'Goes', lines: ['Your settings, the tool and app list, flows and switches', 'Your accounts and sign-ins', 'The logbook and its backups, recorded flights and debriefs'] },
  { title: 'Never touched', lines: ['Bookings, plans and filings: nothing is cancelled', 'The sim and your tools'] },
];
export const views = ['closed', 'open', 'refused', 'done'];

export default function Scene({ view = 'closed' }: { view?: string }) {
  const [open, setOpen] = useState(false), [copy, setCopy] = useState(view === 'refused'), close = () => setOpen(false);
  return (
    <div style={{ padding: 32 }}>
      <Opens now={view !== 'closed'}><Button kind="quiet" press="example" onPress={() => setOpen(true)}>Erase everything</Button></Opens>
      {open && (
        <ResetAsk title="Erase everything?" says="Everything on this PC is deleted, and the first-run setup opens." lists={lists}
          copy={{ on: copy, label: 'Save a copy first', note: 'A zip, in a place you choose.', press: 'copy', onPress: setCopy }} word={{ label: 'Type erase to confirm', press: 'go', onType: () => {} }}
          fault={view === 'refused' ? 'The copy could not be written. Nothing was deleted.' : undefined} note={view === 'done' ? 'It is starting again.' : undefined} over={view === 'done'}
          keep={{ text: 'Keep everything', press: 'keep', onPress: close }} go={{ text: 'Erase everything', press: 'go', disabled: view === 'open', onPress: close }} />
      )}
    </div>
  );
}
export const check = (view?: string): string[] => inTheMiddle(view);
