import { Button } from '../../base/Button.tsx';
import { Scrim } from '../../overlay/Scrim.tsx';
import { State } from '../State.tsx';

// The first view is the open page: the list of all scenes draws it.
export const views = ['open', 'clear', 'dim'];
/** A clear layer can't be seen: its picture would be that of `open`. */
export const kept: Record<string, [number, number][]> = { clear: [] };

export default function Scene({ view = 'open' }: { view?: string }) {
  return (
    <div className="g-states">
      <State name="the page under it"><Button press="example" onPress={() => {}}>Dispatch</Button></State>
      {view !== 'open' && <Scrim dim={view === 'dim'} />}
    </div>
  );
}

export function check(view?: string): string[] {
  const button = document.querySelector('.g-scene button')!.getBoundingClientRect(), there = document.elementFromPoint(button.left + 5, button.top + 5);
  return (view === 'open') === Boolean(there?.closest('button')) ? [] : ['a press goes to the wrong one'];
}
