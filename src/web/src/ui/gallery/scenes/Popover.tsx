import { useRef, useState } from 'react';
import { MoreList } from '../../base/MoreList.tsx';
import { Value } from '../../base/Value.tsx';
import { Popover } from '../../overlay/Popover.tsx';
import { inWindow, Opens } from '../Opens.tsx';

const FEW = [{ label: 'Planned', text: '5,900 kg', tag: 'plan' }, { label: 'On board', text: '3,180 kg' }, { label: 'Read from', text: 'the sim, 4 s ago' }];
const MANY = Array.from({ length: 40 }, (_, i) => ({ label: `Point ${i + 1}`, text: `XEX${String.fromCharCode(65 + (i % 26))}, ${40 + i} nm` }));

export const views = ['closed', 'open', 'over', 'long', 'narrow'];

/** `over`: what opens it stands at the lower right corner. */
export default function Scene({ view = 'closed' }: { view?: string }) {
  const anchor = useRef<HTMLElement>(null), [open, setOpen] = useState(false);
  return (
    <div style={view === 'over' ? { position: 'absolute', right: 18, bottom: 18 } : { padding: 32 }}>
      <Opens now={view !== 'closed'}><Value wire="example" label="Fuel" figure="3,180" unit="kg" more={{ press: 'more.value', open, onPress: (opener) => { anchor.current = opener; setOpen(true); } }} /></Opens>
      <Popover anchor={anchor} open={open} onClose={() => setOpen(false)} title="Fuel" heading close="Close" narrow={view === 'narrow'}><MoreList rows={view === 'long' ? MANY : FEW} /></Popover>
    </div>
  );
}

export function check(view?: string): string[] {
  if (view === 'closed') return [];
  const phone = innerWidth <= 700, selector = phone ? '.wl-bottom-sheet' : '.wl-popover', wrong = inWindow(selector), box = document.querySelector(selector), opener = document.querySelector('.g-opens button')!.getBoundingClientRect();
  if (!box) return wrong;
  const at = box.getBoundingClientRect();
  if (!phone && at.top < opener.bottom && at.bottom > opener.top) wrong.push('it lies over what opened it');
  if (view === 'long' && box.scrollHeight <= box.clientHeight) wrong.push('nothing scrolls');
  if (!box.contains(document.activeElement)) wrong.push('the focus is not in it');
  return wrong;
}
