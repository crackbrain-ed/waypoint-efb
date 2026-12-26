// The line in the room it has in the page, and what is measured in each picture of it.
import { Line, type LineProps } from '../line/Line.tsx';
import { said } from './flight.ts';
import './line.css';
import { PLANE } from './plane.ts';

/** One line, where the page of a scene has its band. */
export const InPage = (props: Omit<LineProps, 'label' | 'list'>) => <Line label="XEXA to XEXB as one line" list={said(props.model)} drawing={PLANE} {...props} />;
/** One line in the room it has in the page. */
export const InBand = (props: Omit<LineProps, 'label' | 'list'>) => <div className="g-band"><InPage {...props} /></div>;

const boxes = (selector: string) => [...document.querySelectorAll<Element>(selector)].map((e) => ({ name: e.matches('.wl-aircraft') ? 'the aircraft' : e.matches('.wl-line__steps') ? 'the steps' : `"${e.textContent}"`, box: e.getBoundingClientRect() }));
/** Nothing stands in the faded ends or outside of the room, and nothing covers a word, the steps, a mark or the aircraft. `hangs`: before a flight the steps hang from the line's band into the space under it. */
export function measure(hangs = false): string[] {
  const line = document.querySelector<SVGElement>('.g-scene .wl-line'), wrong: string[] = [];
  if (!line) return ['no line is drawn'];
  const room = line.getBoundingClientRect(), fade = room.width < 600 ? 32 : 64, faded = (name: string) => line.style.getPropertyValue(name) !== '0%';
  const left = room.left + (faded('--wl-line-in') ? fade : 0), right = room.right - (faded('--wl-line-out') ? fade : 0);
  const words = boxes('.wl-line text'), aircraft = boxes('.wl-line .wl-aircraft'), list = boxes('.wl-line__steps'), marks = boxes('.wl-line-node__mark'), all = [...words, ...aircraft, ...list, ...marks];
  for (const { name, box } of [...all, ...boxes('.wl-line__start')]) {
    if (box.left < left - 1 || box.right > right + 1) wrong.push(`${name} stands in the faded end or outside of the line`);
    if (box.top < room.top - 1 || (box.bottom > room.bottom + 1 && !(hangs && name === 'the steps'))) wrong.push(`${name} stands outside of the line's height`);
  }
  // A word's box is as high as its line of text; the letters are not.
  const over = (a: DOMRect, b: DOMRect) => Math.min(a.right, b.right) - Math.max(a.left, b.left) > 1 && Math.min(a.bottom, b.bottom) - Math.max(a.top, b.top) > 4;
  all.forEach((a, i) => { for (const b of all.slice(i + 1)) if (over(a.box, b.box)) wrong.push(`${a.name} and ${b.name} cover each other`); });
  for (const name of document.querySelectorAll('.wl-line-node__word')) if ((name as SVGTextElement).getComputedTextLength() === 0) wrong.push('a stop has no name');
  return wrong;
}
