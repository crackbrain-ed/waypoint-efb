import { useId } from 'react';
import { Icon } from '../base/Icon.tsx';

/** wayPoint's mark, drawn as in design-system/brand/mark.svg (NavRail.test.ts holds the two together). It needs no sprite, and its colours are its own in every theme. */
export function Mark({ label, className }: { label?: string; className?: string }) {
  // Each mark has names of its own: a hidden one on the same page would take the colours of the others with it.
  const id = useId(), at = (part: string) => `url(#${id}${part})`;
  const colours = (part: string, x1: number, y1: number, x2: number, y2: number, from: string, to: string) => (
    <linearGradient id={id + part} x1={x1} y1={y1} x2={x2} y2={y2}><stop offset="0" stopColor={from} /><stop offset="1" stopColor={to} /></linearGradient>
  );
  return (
    <svg className={className} viewBox="0 0 256 256" role={label ? 'img' : undefined} aria-label={label} aria-hidden={label ? undefined : true}>
      <defs>
        {colours('a', 0, 0, 1, 1, '#a9d8ff', '#5faef0')}
        {colours('b', 1, 0, 0, 1, '#5faef0', '#1f7bcb')}
        {colours('c', 0, 1, 1, 0, '#2c86d3', '#0b66b8')}
        {colours('d', 1, 1, 0, 0, '#0a4f8f', '#0b66b8')}
        <mask id={`${id}m`}><rect width="256" height="256" fill="#fff" /><circle cx="128" cy="128" r="30" fill="#000" /></mask>
      </defs>
      <g mask={at('m')}>
        <path d="M128 8 128 128 8 128Z" fill={at('a')} />
        <path d="M128 8 248 128 128 128Z" fill={at('b')} />
        <path d="M8 128 128 128 128 248Z" fill={at('c')} />
        <path d="M248 128 128 128 128 248Z" fill={at('d')} />
      </g>
    </svg>
  );
}

export interface Place { id: string; name: string; icon: string }
export interface NavRailProps {
  places: Place[];
  /** The id of the place shown. */
  value?: string;
  /** Without it the places are only shown and none can be pressed, as under the lock. */
  onPick?: (id: string) => void;
  /** The press's id, for the wiring. */
  press?: string;
  /** What a screen reader calls the places, and the mark. */
  label: string;
  mark: string;
  /** The last entry of the bar on a phone, where the head has no room for it. It is no place: it opens a sheet. */
  more?: { text: string; press: string; onPress: (from: HTMLElement) => void; open?: boolean; /** What waits in it, and the words for a screen reader. */ count?: { n: number; words: string } };
}

/** The places at the left, at the bottom on a phone. The one shown has bold words and a stroke beside it, so its colour is not its only sign. */
export function NavRail({ places, value, onPick, press, label, mark, more }: NavRailProps) {
  return (
    <nav className="wl-nav-rail" aria-label={label}>
      <Mark className="wl-nav-rail__mark" label={mark} />
      {places.map(({ id, name, icon }) => (
        <button key={id} type="button" className="wl-nav-rail__place" data-press={press} disabled={!onPick} aria-current={id === value ? 'page' : undefined} onClick={() => onPick?.(id)}>
          <Icon name={icon} />
          {name}
        </button>
      ))}
      {more && (
        <button type="button" className="wl-nav-rail__place wl-nav-rail__more" data-press={more.press} aria-haspopup="dialog" aria-expanded={more.open ?? false} onClick={(e) => more.onPress(e.currentTarget)}>
          <Icon name="more" />
          {more.text}
          {more.count && <>{' '}<span className="wl-nav-rail__count">{more.count.n}<span className="wl-said"> {more.count.words}</span></span></>}
        </button>
      )}
    </nav>
  );
}
