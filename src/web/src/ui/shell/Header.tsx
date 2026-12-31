import type { ReactNode } from 'react';
import { Button } from '../base/Button.tsx';
import { Icon } from '../base/Icon.tsx';
import { useOutsInMenu } from '../lib/phone.ts';

/** A way out of wayPoint: a press, or with an address a plain link that the device's own browser opens. */
export type Out = { text: string; press: string; /** Where it leads, for who can't see its sign. */ outside: string } & ({ onPress: () => void } | { href: string });
export interface HeaderProps {
  callsign?: string;
  /** From and to, with the codes in <b>. */
  route?: ReactNode;
  /** Airline and type: cut with "…" where there is no room. */
  meta?: string;
  /** The time now, as "09:50Z". */
  clock?: string;
  /** Makes the clock a button that opens your own time, with its name for who can't see it. */
  clockMore?: { press: string; name: string; open: boolean; onPress: (from: HTMLElement) => void };
  /** The page has lost wayPoint: the clock stands. */
  old?: boolean;
  /** A NetState. */
  net?: ReactNode;
  /** Only those that can be used now. A narrow window does not draw them: there the menu of the online state has them. */
  outs?: Out[];
  /** How the flight goes, where that is not as planned. On a phone it stands under the clock, `apart` on a line of its own there. */
  sign?: { icon: string; text: string; tone: string; apart?: boolean; wire: string; press: string; open: boolean; onPress: (from: HTMLElement) => void };
  /** One quiet press at the end, before the clock. */
  more?: ReactNode;
}

function Way({ out }: { out: Out }) {
  const words = <>{out.text}<Icon name="external" size={18} label={out.outside} /></>;
  if ('onPress' in out) return <Button kind="link" press={out.press} onPress={out.onPress}>{words}</Button>;
  // Nothing in the tablet follows a link: there each way out is a press.
  if (__TABLET__) return null;
  // Only an address of the web: anything else would run in the page.
  return /^https:\/\//i.test(out.href) ? <a className="wl-button wl-button--link wl-header__out" href={out.href} target="_blank" rel="noreferrer" data-press={out.press}>{words}</a> : null;
}

/** One line that never breaks: what gives way is the airline, then on a phone the end of a very wide callsign, never the clock. */
export function Header({ callsign, route, meta, clock, clockMore, old = false, net, outs = [], sign, more }: HeaderProps) {
  const time = { className: 'wl-header__clock', 'data-v': 'head.clock', 'data-state': old ? 'stale' : undefined }, narrow = useOutsInMenu();
  return (
    <header className="wl-header" data-align="left" data-apart={sign?.apart || undefined}>
      {callsign && <span className="wl-header__id" data-v="head.callsign">{callsign}</span>}
      {route && <span className="wl-header__route" data-v="head.route">{route}</span>}
      {net}
      {meta && !(sign && narrow) && <span className="wl-header__meta" data-v="head.meta">{meta}</span>}
      {!narrow && outs.length > 0 && <span className="wl-header__outs">{outs.map((out) => <Way key={out.press} out={out} />)}</span>}
      <span className="wl-header__end" data-align="right">
        {sign && <button type="button" className="wl-header__sign" data-tone={sign.tone} data-v={sign.wire} data-press={sign.press} aria-haspopup="dialog" aria-expanded={sign.open} onClick={(e) => sign.onPress(e.currentTarget)}><Icon name={sign.icon} size={18} />{sign.text}<Icon name="chevron-down" size={18} /></button>}
        {more && <div className="wl-header__more">{more}</div>}
        {clock && (clockMore ? <button type="button" {...time} data-press={clockMore.press} aria-haspopup="dialog" aria-expanded={clockMore.open} onClick={(e) => clockMore.onPress(e.currentTarget)}>{clock}<span className="wl-said">, {clockMore.name}</span></button> : <span {...time}>{clock}</span>)}
      </span>
    </header>
  );
}
