import './debrief-whole.css';
import Debrief from './debrief.tsx';

/** The debrief from its head to its last row, in one picture: the other scene shows what a window holds. */
export const views = ['done', 'cleared', 'first', 'unrecorded'];
export const sizes: [number, number][] = [[1392, 4500], [390, 6500]];
export const kept = sizes;
export default function Whole({ view }: { view?: string }) { return <div className="g-whole"><Debrief view={view} /></div>; }
/** Nothing of the rows is wider than the page, no word lies on another in a row, and none is cut off below. */
export function check(): string[] {
  const rows = document.querySelector('.wl-app-shell__below')!, wide = [...rows.querySelectorAll('*')].filter((e) => !e.closest('.wl-said, svg') && e.getBoundingClientRect().right > innerWidth + 1), end = rows.getBoundingClientRect().bottom;
  const on = [...rows.querySelectorAll('li, .wl-page-insights__head')].find((row) => {
    const words = [...row.children].map((e) => { const range = document.createRange(); range.selectNodeContents(e); return range.getBoundingClientRect(); });
    return words.some((a, i) => words.slice(i + 1).some((b) => a.left < b.right - 1 && b.left < a.right - 1 && a.top < b.bottom - 1 && b.top < a.bottom - 1));
  });
  return [...(on ? [`words lie on each other: ${on.textContent?.slice(0, 40)}`] : []), ...(wide.length ? [`the rows are wider than the page: ${wide[0].textContent?.slice(0, 40)}`] : []), ...(sizes.some(([, height]) => height === innerHeight) && end > innerHeight ? [`the page ends ${Math.round(end - innerHeight)} px under the picture`] : [])];
}
