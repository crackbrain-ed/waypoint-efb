import { useLayoutEffect, useRef } from 'react';
import { airportLine, useAirport } from '../airports.ts';

/** One row of the list under a field: an airport, or a flight to one. */
export interface Choice {
  key: string;
  code: string;
  name: string | null;
  /** What else names it, and takes it when it is typed whole: the IATA code, or the callsign. */
  other: string | null;
  /** Said at the end of the row, with what it is. */
  aside?: { words: string; label?: string } | null;
  pick: () => void;
}

/** The list keeps this far from the edge of what is in sight. */
const GAP = 8;

/** Brings the whole list into sight: the page moves up as far as the field allows, and a list that still doesn't fit scrolls. */
function fit(list: HTMLElement) {
  list.style.maxHeight = '';
  const view = window.visualViewport;
  const strip = document.querySelector('.fx-strip')?.getBoundingClientRect();
  const floor = Math.min(view ? view.offsetTop + view.height : window.innerHeight, strip?.height ? strip.top : Infinity) - GAP;
  const over = list.getBoundingClientRect().bottom - floor;
  if (over <= 0) return;
  let page = list.parentElement;
  while (page && !(/auto|scroll/.test(getComputedStyle(page).overflowY) && page.scrollHeight > page.clientHeight)) page = page.parentElement;
  const scroller = page ?? document.scrollingElement;
  const field = list.closest('.wp-airport-field') ?? list;
  if (scroller) scroller.scrollTop += Math.max(0, Math.min(over, field.getBoundingClientRect().top - Math.max(0, scroller.getBoundingClientRect().top) - GAP));
  const left = floor - list.getBoundingClientRect().top;
  if (left > 0 && left < list.offsetHeight) list.style.maxHeight = `${left}px`;
}

/** The suggestions under an airport box: the ICAO code big, then city and name small and muted, the IATA code in small caps. */
export function AirportSuggest({ id, choices, active, label }: { id: string; choices: Choice[]; active: number; label: string }) {
  const box = useRef<HTMLUListElement>(null);
  const shown = choices.map((c) => c.key).join(' ');
  useLayoutEffect(() => {
    if (!box.current) return undefined;
    const again = () => { if (box.current) fit(box.current); };
    again();
    // A phone's keyboard comes up after the list.
    window.visualViewport?.addEventListener('resize', again);
    return () => window.visualViewport?.removeEventListener('resize', again);
  }, [shown]);
  // The arrows never leave the row they are on out of sight.
  useLayoutEffect(() => {
    const list = box.current;
    const row = list?.children[active] as HTMLElement | undefined;
    if (!list || !row) return;
    if (row.offsetTop < list.scrollTop) list.scrollTop = row.offsetTop;
    else if (row.offsetTop + row.offsetHeight > list.scrollTop + list.clientHeight) list.scrollTop = row.offsetTop + row.offsetHeight - list.clientHeight;
  }, [active, shown]);
  if (choices.length === 0) return null;
  return (
    <ul className="wp-airport-suggest" id={id} ref={box} role="listbox" aria-label={label}>
      {choices.map((c, i) => (
        <li key={c.key} id={`${id}-${i}`} role="option" aria-selected={i === active} className="wp-airport-suggest__row"
          // The box keeps its focus, so leaving it takes nothing before the press does.
          onMouseDown={(e) => e.preventDefault()} onClick={c.pick}>
          <span className="wp-airport-suggest__code">{c.code}</span>
          <span className="wp-airport-suggest__name">{c.name ?? ''}</span>
          {c.aside && <span className="wp-airport-suggest__iata" aria-label={c.aside.label}>{c.aside.words}</span>}
        </li>
      ))}
    </ul>
  );
}

/** A code with its airport's name small and muted beside or under it; the code alone when nobody knows the name. */
export function AirportName({ code, className = 'wp-airport__name' }: { code: string | null | undefined; className?: string }) {
  const line = airportLine(useAirport(code));
  return line ? <span className={className} title={line}>{line}</span> : null;
}
