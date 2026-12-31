import type { ReactNode } from 'react';
import { Button } from '../base/Button.tsx';
import { Icon } from '../base/Icon.tsx';
import { WorkingRing } from '../base/WorkingRing.tsx';

export interface BannerAction {
  text: string;
  press: string;
  onPress: (from: HTMLElement | null) => void;
  /** It leads out: the browser follows it and `onPress` only hears of it. */
  href?: string;
  /** It opens a panel: whether that is open. */
  opens?: boolean;
  busy?: boolean;
}
export interface BannerProps {
  tone?: 'plain' | 'caution';
  /** Its sign: a caution is not told by its colour alone. */
  icon: string;
  text: string;
  /** What ticks after the words, as " in 8 s". It is seen and not read out at each second. */
  count?: string;
  /** A second sentence, after what ticks. */
  then?: string;
  /** wayPoint is at work: the ring turns around the sign. Left out where nothing is. */
  work?: boolean;
  /** In a panel, under others: its presses stand under the words, on the panel's own ground. */
  inPanel?: boolean;
  /** Its ids, for the wiring: of the value, and of the action it shows. */
  wire?: string;
  act?: string;
  actions?: BannerAction[];
}

function Action({ text, press, onPress, href, opens, busy }: BannerAction): ReactNode {
  // Nothing in the tablet follows a link.
  if (href) return !__TABLET__ && /^https:\/\//i.test(href) ? <a className="wl-button wl-button--link" href={href} target="_blank" rel="noreferrer" data-press={press} onClick={(e) => onPress(e.currentTarget)}>{text}<Icon name="external" size={18} /></a> : null;
  if (opens !== undefined) return <button type="button" className="wl-button wl-button--link" data-press={press} aria-haspopup="dialog" aria-expanded={opens} onClick={(e) => onPress(e.currentTarget)}>{text}</button>;
  return <Button kind="link" press={press} busy={busy} onPress={() => onPress(null)}>{text}</Button>;
}

/** One line across the page about wayPoint itself. The page shows one at a time. */
export function Banner({ tone = 'plain', icon, text, count, then, work, inPanel, wire, act, actions = [] }: BannerProps) {
  return (
    <div className={inPanel ? 'wl-banner wl-banner--panel' : 'wl-banner'} data-tone={tone} data-v={wire} data-act={act}>
      {work === undefined ? <Icon name={icon} size={18} /> : <WorkingRing icon={icon} work={work} />}
      <p className="wl-banner__text"><span role="status">{text}</span>{count && <span className="wl-banner__count" aria-hidden="true">{count}</span>}{then && <span role="status">. {then}</span>}</p>
      {actions.length > 0 && <span className="wl-banner__actions">{actions.map((a) => <Action key={a.press + a.text} {...a} />)}</span>}
    </div>
  );
}
