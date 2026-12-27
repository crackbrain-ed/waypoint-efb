import { Children, isValidElement, useLayoutEffect, useRef, type ReactNode } from 'react';
import { LeadValue } from './LeadValue.tsx';
import { isDrawn, Value, type ValueProps } from './Value.tsx';

/** From this many small values on they stand in rows of three beside the large one, else in one row with it. */
const ROWS_FROM = 4;

/** Two units with more letters than this do not fit a phone's three columns. */
const LONG_UNIT = 9;
const long = (one: ReactNode) => isValidElement<ValueProps>(one) && (one.props.unit?.length ?? 0) > LONG_UNIT;

/** What takes a place: not nothing, and no value without a figure and a sign, which draws nothing. */
const drawn = (node: ReactNode) => Children.toArray(node).filter((one) => !isValidElement<ValueProps>(one) || (one.type !== Value && one.type !== LeadValue) || isDrawn(one.props));

/** How close the values stand: as wide as their words are, then with less air between them, then in two columns beside the large one. */
const CLOSER = ['true', 'less', 'two'] as const;

/** A figure that reaches out of its place, or a unit or a word that ends in dots. Of a large word the dots are meant. */
function cut(grid: HTMLElement): boolean {
  const right = (e: Element) => e.getBoundingClientRect().right, large = grid.querySelector('.wl-lead-value__figure')?.lastElementChild;
  if (large && !large.matches('.wl-lead-value__word') && right(large) > right(large.closest('li')!) + 1) return true;
  return [...grid.querySelectorAll<HTMLElement>('.wl-value')].some((value) => {
    const figure = value.querySelector('.wl-value__figure'), last = figure?.lastElementChild;
    return (last && right(last) > right(value.parentElement!) + 1) || [...value.querySelectorAll<HTMLElement>('.wl-value__unit, .wl-value__word, .wl-value__sign')].some((e) => {
      const letters = document.createRange();
      letters.selectNodeContents(e);
      return e.scrollWidth > e.clientWidth || (letters.getBoundingClientRect?.().right ?? 0) > right(e) + 0.5;
    });
  });
}

/**
 * Whether the values stand in steps or, where these need more than the place has, closer, until no figure and no unit is cut. Once in two
 * columns they stay there (`two`) while the same values stand in the same place: a digit more or less moves nothing on the page.
 */
function fit(grid: HTMLElement, two: boolean): boolean {
  // The place is as wide as it is without the steps: they may push it wider.
  grid.dataset.close = 'true';
  const place = grid.getBoundingClientRect().right;
  delete grid.dataset.close;
  if (two) { grid.dataset.close = 'two'; return true; }
  if (Math.max(...[...grid.children].map((e) => e.getBoundingClientRect().right)) <= place + 1) return false;
  for (const close of CLOSER) {
    grid.dataset.close = close;
    if (!cut(grid)) return close === 'two';
  }
  return true;
}

/**
 * The large value and up to seven small ones, all on common lines. One that is not drawn takes no place, so give the values themselves, not a component around them. `under` has a row of
 * its own below them, for the frequency where the window is narrow; whoever gives it decides when.
 */
export function ValueGrid({ lead, children, under }: { lead?: ReactNode; children?: ReactNode; under?: ReactNode }) {
  const [large] = drawn(lead), small = drawn(children), below = drawn(under), rows = small.length >= ROWS_FROM, two = small.filter(long).length > 1;
  const grid = useRef<HTMLUListElement>(null), held = useRef(''), stays = useRef('');
  // A reading that says the same in the same place writes nothing.
  useLayoutEffect(() => {
    const now = `${grid.current!.parentElement!.clientWidth} ${[...grid.current!.children].map((e) => e.textContent).join('|')}`;
    if (now === held.current) return;
    const same = now.replace(/[\d.,:]+/g, '0');
    stays.current = fit(grid.current!, stays.current === same) ? same : '';
    held.current = now;
  });
  useLayoutEffect(() => {
    const again = () => { if (grid.current) stays.current = fit(grid.current, false) ? held.current.replace(/[\d.,:]+/g, '0') : ''; };
    window.addEventListener('resize', again);
    document.fonts?.ready.then(again);
    return () => window.removeEventListener('resize', again);
  }, []);
  return (
    <ul ref={grid} className={`wl-value-grid${rows ? '' : ' wl-value-grid--row'}${large ? '' : ' wl-value-grid--plain'}${two ? ' wl-value-grid--two' : ''}${isValidElement<{ word?: boolean }>(large) && large.props.word ? ' wl-value-grid--word' : ''}`}>
      {large && <li className="wl-value-grid__item wl-value-grid__lead">{large}</li>}
      {small.map((value, i) => <li className="wl-value-grid__item" key={isValidElement(value) ? value.key : i}>{value}</li>)}
      {below.length > 0 && <li className="wl-value-grid__item wl-value-grid__under">{below}</li>}
    </ul>
  );
}
