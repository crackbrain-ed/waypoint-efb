import { EventLine } from '../../data/EventLine.tsx';
import { State } from '../State.tsx';

const more = { opens: 'opens Events', press: 'example', onOpen: () => {} };
export const views = ['states', 'focus'];
/** A phone has no line to focus: its picture would be that of `states`. */
export const kept: Record<string, [number, number][]> = { focus: [[1280, 800], [1024, 768], [1392, 814], [800, 1280]] };
export const keys = { focus: ['Tab'] };

export default function Scene() {
  return (
    <div className="g-states">
      <State name="an event at the airport, not on a phone"><div style={{ width: '100%', maxWidth: 346 }}><EventLine event={{ name: 'Example Morning', when: '10 to 13Z', who: 'the network' }} {...more} /></div></State>
      <State name="no room for whose it is"><div style={{ width: '100%', maxWidth: 318 }}><EventLine event={{ name: 'Example Focus Week', when: 'until 14 Jun', who: 'Example Airline' }} {...more} /></div></State>
      <State name="not now"><div style={{ width: '100%', maxWidth: 346 }}><EventLine event={{ name: 'Example Morning', when: '10 to 13Z', who: 'the network' }} {...more} disabled /></div></State>
      <State name="a long name is cut"><div style={{ width: '100%', maxWidth: 346 }}><EventLine event={{ name: 'Example Morning with a name that goes on for a while', when: '10 to 13Z', who: 'the network' }} {...more} /></div></State>
    </div>
  );
}

/** The name is cut only once whose it is has gone, and that goes whole. */
export function cut(line: Element): string[] {
  const [name, who, word] = ['name', 'who', 'word'].map((part) => line.querySelector(`.wl-event-line__${part}`)), at = who?.getBoundingClientRect(), on = word?.getBoundingClientRect();
  if (!at?.height || !on) return [];
  const seen = on.top < at.bottom - 1, wrong: string[] = [];
  if (seen && name!.scrollWidth > name!.clientWidth) wrong.push(`"${name!.textContent}" is cut beside whose it is`);
  if (seen && on.right > at.right + 1) wrong.push(`whose "${name!.textContent}" is, is cut`);
  return wrong;
}

export function check(): string[] {
  const wrong: string[] = [], phone = innerWidth <= 700;
  for (const line of document.querySelectorAll('.wl-event-line')) {
    if (!phone) wrong.push(...cut(line));
    if (line.checkVisibility() === phone) wrong.push(phone ? 'a phone has the line' : 'the line is not there');
    if (!phone && (line.getBoundingClientRect().height > 45 || line.scrollWidth > line.clientWidth + 1)) wrong.push(`"${line.textContent}" is not one line`);
  }
  return wrong;
}
