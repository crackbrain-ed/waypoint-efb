import { EventLine } from '../../data/EventLine.tsx';
import { State } from '../State.tsx';

const more = { opens: 'opens Events', press: 'example', onOpen: () => {} };
export const views = ['states', 'focus'];
export const keys = { focus: ['Tab'] };

export default function Scene() {
  return (
    <div className="g-states">
      <State name="an event at the airport, not on a phone"><div style={{ width: '100%', maxWidth: 346 }}><EventLine event={{ name: 'Example Morning', when: 'the network, 10 to 13Z' }} {...more} /></div></State>
      <State name="a long name is cut"><div style={{ width: '100%', maxWidth: 346 }}><EventLine event={{ name: 'Example Morning with a name that goes on for a while', when: 'the network, 10 to 13Z' }} {...more} /></div></State>
    </div>
  );
}

export function check(): string[] {
  const wrong: string[] = [], phone = innerWidth <= 700;
  for (const line of document.querySelectorAll('.wl-event-line')) {
    if (line.checkVisibility() === phone) wrong.push(phone ? 'a phone has the line' : 'the line is not there');
    if (!phone && (line.getBoundingClientRect().height > 45 || line.scrollWidth > line.clientWidth + 1)) wrong.push(`"${line.textContent}" is not one line`);
  }
  return wrong;
}
