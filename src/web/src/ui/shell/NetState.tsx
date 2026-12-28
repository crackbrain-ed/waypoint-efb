import type { Ref } from 'react';

export type NetStateName = 'notYet' | 'connecting' | 'online' | 'lost' | 'away' | 'offline' | 'unknown';
export interface NetStateProps {
  state: NetStateName;
  text: string;
  /** Shorter words for a phone, where the head has no room for the others. */
  short?: string;
  /** The page has lost wayPoint: this was so last, and nobody knows whether it still is. */
  old?: boolean;
  /** wayPoint is connecting just now: the small ring turns only then. */
  work?: boolean;
  /** Opens the menu, beside the button that is given; without it the state is only told. */
  onPress?: (opener: HTMLElement) => void;
  press?: string;
  /** The menu is open. */
  open?: boolean;
  /** The state while it is only told: it can take the focus of a menu that is gone. */
  plain?: Ref<HTMLSpanElement>;
}

/** The online state beside the callsign. Each state has its words and its own mark, so none is told by colour alone. */
export function NetState({ state, text, short, old = false, work = false, onPress, press, open = false, plain }: NetStateProps) {
  const said = {
    className: 'wl-net-state', 'data-v': 'head.net', 'data-state': state, 'data-old': old || undefined, 'data-work': state === 'connecting' && work && !old ? 'on' : 'off',
    children: <>
      <span className="wl-net-state__mark" />
      {short ? <><span className="wl-net-state__long">{text}</span><span className="wl-net-state__short">{short}</span></> : text}
    </>,
  };
  return onPress ? <button type="button" {...said} data-press={press} aria-haspopup="menu" aria-expanded={open} onClick={(e) => onPress(e.currentTarget)} /> : <span {...said} ref={plain} tabIndex={-1} />;
}
