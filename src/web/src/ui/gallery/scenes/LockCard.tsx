import { useState } from 'react';
import { Button } from '../../base/Button.tsx';
import { LockCard } from '../../shell/LockCard.tsx';
import { State } from '../State.tsx';

// The first view is the open page: the list of all scenes draws it, and the card would lie over the whole list.
export const views = ['open', 'locked', 'wrong', 'wait'];

export default function Scene({ view = 'open' }: { view?: string }) {
  const [locked, setLocked] = useState(view !== 'open');
  return (
    <div className="g-states">
      <State name="the page under it"><Button press="example" onPress={() => setLocked(true)}>Lock</Button></State>
      <State name="another control"><input aria-label="Under the lock" placeholder="Under the lock" style={{ minHeight: 44 }} /></State>
      {locked && (
        <LockCard title="Locked" label="PIN" unlock="Unlock" press="unlock" onUnlock={() => setLocked(false)} note="1 thing waits for you."
          message={{ wrong: 'Wrong PIN.', wait: 'Wait 30 s, then try again.' }[view]} waiting={view === 'wait'} />
      )}
    </div>
  );
}

/** With the card shown every point of the window is the card's, and nothing else takes the focus. */
export function check(view?: string): string[] {
  const card = document.querySelector('.wl-lock-card'), wrong: string[] = [];
  if (!card) return view === 'open' ? [] : ['no card'];
  for (let x = 2; x < innerWidth; x += 24) for (let y = 2; y < innerHeight; y += 24) if (!card.contains(document.elementFromPoint(x, y))) wrong.push(`something else is at ${x}, ${y}`);
  const field = card.querySelector<HTMLElement>('input')!, was = document.activeElement as HTMLElement;
  if (view !== 'wait' && was !== field) wrong.push('the field does not have the focus');
  for (const other of document.querySelectorAll<HTMLElement>('button, input, a, [tabindex]')) {
    if (card.contains(other)) continue;
    other.focus();
    if (document.activeElement === other) wrong.push(`"${other.textContent}" takes the focus`);
  }
  was.focus();
  return wrong.slice(0, 5);
}
