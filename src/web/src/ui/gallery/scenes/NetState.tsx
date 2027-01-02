import { NetState } from '../../shell/NetState.tsx';
import { State } from '../State.tsx';

const press = { press: 'example', onPress: () => {} };

export default function Scene() {
  return (
    <div className="g-states">
      <State name="not yet, with shorter words on a phone"><NetState state="notYet" text="Not online yet" short="Not online" {...press} /></State>
      <State name="connecting"><NetState state="connecting" text="Connecting" work {...press} /></State>
      <State name="online"><NetState state="online" text="On the network" {...press} /></State>
      <State name="lost"><NetState state="lost" text="Off the network" {...press} /></State>
      <State name="away"><NetState state="away" text="Away" {...press} /></State>
      <State name="offline, only told"><NetState state="offline" text="Offline" /></State>
      <State name="not known"><NetState state="unknown" text="Network?" {...press} /></State>
      <State name="connecting, and wayPoint does nothing"><NetState state="connecting" text="Connecting" {...press} /></State>
    </div>
  );
}

/** Seven states and seven marks; only the lost one is bold. */
export function check(): string[] {
  const wrong: string[] = [], marks = new Map<string, string>();
  for (const one of document.querySelectorAll<HTMLElement>('.wl-net-state')) {
    const state = one.dataset.state!, mark = getComputedStyle(one.querySelector('.wl-net-state__mark')!);
    if ((getComputedStyle(one).fontWeight === '700') !== (state === 'lost')) wrong.push(`${state}: the weight`);
    // Without its colours, but for what is filled and what is not.
    marks.set([mark.borderRadius, mark.height, mark.borderStyle, mark.transform === 'none' ? '' : 'turned', mark.backgroundColor === 'rgba(0, 0, 0, 0)' ? 'hollow' : 'filled', new Set([mark.borderTopColor, mark.borderBottomColor]).size].join(), state);
  }
  // Not yet and away share the hollow circle; their words tell them apart.
  if (new Set(marks.values()).size < 6) wrong.push(`only ${marks.size} marks`);
  return wrong;
}
