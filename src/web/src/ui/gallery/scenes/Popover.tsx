import { useRef, useState } from 'react';
import { flushSync } from 'react-dom';
import { MoreList } from '../../base/MoreList.tsx';
import { Value } from '../../base/Value.tsx';
import { Popover } from '../../overlay/Popover.tsx';
import { afterPictures } from '../look.ts';
import { inWindow, Opens } from '../Opens.tsx';

const FEW = [{ label: 'Planned', text: '5,900 kg', tag: 'plan' }, { label: 'On board', text: '3,180 kg' }, { label: 'Read from', text: 'the sim, 4 s ago' }];
const MANY = Array.from({ length: 40 }, (_, i) => ({ label: `Point ${i + 1}`, text: `XEX${String.fromCharCode(65 + (i % 26))}, ${40 + i} nm` }));

export const views = ['closed', 'open', 'over', 'long', 'narrow'];
/** A phone shows a sheet, narrow or not: its picture would be that of `open`. */
export const kept: Record<string, [number, number][]> = { narrow: [[1280, 800], [1024, 768], [1392, 814], [800, 1280]] };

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

/** After Escape nothing is left where it was: a press there reaches the page, and the focus is back on what opened it. */
function closes(): string[] {
  const box = document.querySelector('.wl-popover, .wl-bottom-sheet'), opener = document.querySelector('.g-opens button');
  if (!box) return ['it is not open'];
  const { left, top, right, bottom } = box.getBoundingClientRect(), wrong: string[] = [];
  flushSync(() => { document.activeElement!.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape', bubbles: true, cancelable: true })); });
  if (document.querySelector('.wl-popover, .wl-bottom-sheet, .wl-scrim')) wrong.push('Escape leaves something of it');
  for (const [x, y] of [[(left + right) / 2, (top + bottom) / 2], [left + 12, top + 12], [right - 12, top + 12], [left + 12, bottom - 12], [right - 12, bottom - 12]]) {
    const at = document.elementFromPoint(x, y);
    if (at && box.contains(at)) wrong.push('a press where it was does not reach the page');
  }
  if (document.activeElement !== opener) wrong.push('the focus is not back on what opened it');
  return wrong;
}

export function check(view?: string): string[] {
  if (view === 'closed') return [];
  afterPictures(closes);
  const phone = innerWidth <= 700, selector = phone ? '.wl-bottom-sheet' : '.wl-popover', wrong = inWindow(selector), box = document.querySelector(selector), opener = document.querySelector('.g-opens button')!.getBoundingClientRect();
  if (!box) return wrong;
  const at = box.getBoundingClientRect();
  if (!phone && at.top < opener.bottom && at.bottom > opener.top) wrong.push('it lies over what opened it');
  if (view === 'long' && box.scrollHeight <= box.clientHeight) wrong.push('nothing scrolls');
  if (!box.contains(document.activeElement)) wrong.push('the focus is not in it');
  return wrong;
}
