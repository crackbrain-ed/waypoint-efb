import { useState } from 'react';
import { Button } from '../../base/Button.tsx';
import { MoreList } from '../../base/MoreList.tsx';
import { Sentence } from '../../base/Sentence.tsx';
import { BottomSheet } from '../../overlay/BottomSheet.tsx';
import { inWindow, Opens } from '../Opens.tsx';

const row = (i: number) => ({ label: `Point ${i + 1}`, text: `${40 + i} nm` });

export const views = ['closed', 'short', 'long', 'caution'];

export default function Scene({ view = 'closed' }: { view?: string }) {
  const [open, setOpen] = useState(false);
  return (
    <div style={{ padding: 18 }}>
      <Opens now={view !== 'closed'}><Button kind="quiet" press="example" onPress={() => setOpen(true)}>The facts</Button></Opens>
      {view === 'caution' && <div style={{ paddingTop: 200 }}><Sentence tone="caution">Your altimeter differs from the plan.</Sentence></div>}
      <BottomSheet open={open} onClose={() => setOpen(false)} title="Fuel" close="Close"><MoreList rows={Array.from({ length: view === 'short' ? 3 : 30 }, (_, i) => row(i))} /></BottomSheet>
    </div>
  );
}

export function check(view?: string): string[] {
  if (view === 'closed') return [];
  const wrong = inWindow('.wl-bottom-sheet'), box = document.querySelector('.wl-bottom-sheet')!, at = box.getBoundingClientRect();
  if (at.height > innerHeight * 0.8 + 1) wrong.push('it is higher than 80 % of the window');
  if (view !== 'short' && box.scrollHeight <= box.clientHeight) wrong.push('nothing scrolls');
  const said = document.querySelector('.wl-sentence__words');
  if (said && said.getBoundingClientRect().bottom > at.top) wrong.push('it covers the caution');
  box.scrollTop = 200;
  if (view === 'long' && box.querySelector('button')!.getBoundingClientRect().top < at.top) wrong.push('the close button scrolls away');
  box.scrollTop = 0;
  return wrong;
}
