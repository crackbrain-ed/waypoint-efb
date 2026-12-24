import { Button } from '../../base/Button.tsx';
import { Icon } from '../../base/Icon.tsx';
import { State } from '../State.tsx';

const press = { press: 'example', onPress: () => {} };
const LONG = 'Fly the plan you made for this flight this morning, from XEXA to XEXB with the alternate XEXC';

export const views = ['states', 'focus', 'long'];
export const keys = { focus: ['Tab'] };

export default function Scene({ view }: { view?: string }) {
  if (view === 'long') {
    return (
      <div className="g-states">
        <State name="filled"><Button icon="play" {...press}>{LONG}</Button></State>
        <State name="quiet"><Button kind="quiet" icon="coffee" {...press}>{LONG}</Button></State>
        <State name="link"><Button kind="link" {...press}>{LONG}</Button></State>
      </div>
    );
  }
  if (view === 'focus') return <div className="g-states"><State name="reached by the keyboard"><Button icon="play" {...press}>Dispatch</Button></State></div>;
  return (
    <div className="g-states">
      <State name="filled"><Button icon="play" {...press}>Dispatch</Button></State>
      <State name="opens a page of its own"><Button {...press}>Open the page<Icon name="external" size={18} /></Button></State>
      <State name="quiet"><Button kind="quiet" icon="coffee" {...press}>Step away</Button></State>
      <State name="link"><Button kind="link" {...press}>Fly that plan</Button></State>
      <State name="busy"><Button kind="quiet" busy {...press}>Booking</Button></State>
      <State name="disabled"><div className="g-row"><Button icon="play" disabled {...press}>Dispatch</Button><Button kind="link" disabled {...press}>Fly that plan</Button></div></State>
      <State name="wide"><Button wide {...press}>Unlock</Button></State>
    </div>
  );
}

/** 44 px high with 16 px text, 48 px at a phone's width, 8 px corners; the ring around the one reached by the keyboard. */
export function check(view?: string): string[] {
  const phone = innerWidth <= 700, wrong: string[] = [];
  for (const button of document.querySelectorAll<HTMLElement>('.wl-button')) {
    const { height } = button.getBoundingClientRect(), style = getComputedStyle(button), say = (what: string) => wrong.push(`"${button.textContent}": ${what}`);
    if (view !== 'long' && Math.round(height) !== (phone ? 48 : 44)) say(`${height} px high`);
    if (style.fontSize !== '16px') say(`text of ${style.fontSize}`);
    if (style.borderTopLeftRadius !== '8px') say(`corners of ${style.borderTopLeftRadius}`);
    if (view === 'focus' && (document.activeElement !== button || style.outlineStyle !== 'solid' || style.outlineWidth !== '2px')) say('no ring for the keyboard');
  }
  return wrong;
}
