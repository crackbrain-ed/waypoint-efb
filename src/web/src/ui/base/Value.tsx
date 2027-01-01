import { useCallback, useLayoutEffect, useRef, type MouseEvent, type ReactNode } from 'react';
import { atEdge, atEdges } from '../lib/letters.ts';
import { usePhone } from '../lib/phone.ts';
import { Digits } from './Digits.tsx';
import { Icon } from './Icon.tsx';
import { Tag } from './Tag.tsx';

export interface ValueProps {
  /** The value's id, for the wiring. */
  wire: string;
  label?: string;
  /** Null or left out where a sign stands. Without both nothing is drawn. */
  figure?: string | null;
  /** The figure drawn as a number that opens something. */
  drawn?: ReactNode;
  unit?: string;
  /** Beside the label. `muted`: what it says is not read. `icon`: the sign of a caution, in the tag. `said`: what its colour means, only read out. */
  tag?: { wire?: string; text: string; tone?: 'plain' | 'caution'; muted?: boolean; icon?: string; said?: string };
  /** Before the label: the kind of an ATC station. */
  icon?: string;
  /** `sign`: the short word in place of a figure. */
  state?: 'ok' | 'sign';
  sign?: string;
  /** The figure is the last reading and this its age, as "2 min old". It is muted, does not roll, and the age stands in place of `under`.
   *  True: it is as old as all the others, and the sentence of the page says so once. */
  old?: string | true;
  /** A second line, such as the plan's level under the one flown. `whole`: it goes on in another line and never ends in dots. */
  under?: { wire?: string; text: string; whole?: true };
  /** What it was before, for a moment after it changed. It takes no room: nothing moves as it comes and goes. */
  was?: string;
  /** Turns the wind's arrow; 0 points up. */
  toDeg?: number;
  /** Makes it a button that opens its list, with a small arrow down. The list itself is drawn outside the value, beside the button that is given. */
  more?: { press: string; open: boolean; onPress: (opener: HTMLElement) => void };
  /** The ATC station to call: its frequency is larger. */
  call?: boolean;
  /** On a phone its words go on in a second line and never end in dots. */
  whole?: boolean;
  /** The station after it: its frequency, the sign of its kind, its name and when. */
  next?: { wire?: string; figure: string; icon?: string; text: string };
}

/** What rolls: a number, a time, a level. A code or a word does not. */
const ROLLS = /^(about |FL)?[+-]?\d[\d,.:]*$/;

/** Whether anything is drawn: a figure, the sign in its place, or the station after it alone. */
export const isDrawn = ({ state, figure, sign, next }: Pick<ValueProps, 'state' | 'figure' | 'sign' | 'next'>) => Boolean(sign || next || (state !== 'sign' && figure));

/** So many letters of a tag stand whole beside "Level" in a third of a phone's width: "QNH 1013". */
const BESIDE = 8;

/** A value whose button becomes text, or text a button, keeps the focus that was on it or in its open list. It is taken from nothing else. */
function useKeptFocus(open: boolean) {
  const at = useRef<HTMLElement | null>(null), had = useRef(false), wasOpen = useRef(open);
  // React lets go of the old element while it still has the focus.
  const its = useCallback((element: HTMLElement | null) => { if (!element) had.current = at.current === document.activeElement; at.current = element; }, []);
  useLayoutEffect(() => {
    const now = at.current, ours = had.current || (wasOpen.current && !open);
    had.current = false;
    wasOpen.current = open;
    if (!ours || !now || document.activeElement !== document.body) return;
    if (!now.matches('button')) now.tabIndex = -1;
    now.focus({ preventScroll: true });
  });
  return its;
}

/** The parts of a small and of the large value. The last visible one is always the last child: the height and the line a row stands on come from it. */
export function Reading({ block, kind, wire, label, figure, drawn, unit, tag, icon, state = 'ok', sign, old, was, under, toDeg, more, whole, next }: ValueProps & {
  block: 'wl-value' | 'wl-lead-value'; kind?: string;
}) {
  const phone = usePhone(), its = useKeptFocus(more?.open ?? false);
  if (!isDrawn({ state, figure, sign, next })) return null;
  const shown = state === 'sign' ? null : figure || null, stale = Boolean(shown && old), aged = typeof old === 'string' && stale;
  // On a phone a caution with its sign, or a long tag, would cut the label: it stands under the figure then, a caution in place of
  // the second line, which its list has too.
  const low = phone && block === 'wl-value' && !!tag && !!shown && (tag.tone === 'caution' || tag.text.length > BESIDE);
  const second = aged ? { wire: undefined, text: old, whole: undefined } : low && tag.tone === 'caution' ? undefined : under;
  // After the label or its tag, at every size; after the figure only where there is neither.
  const opens = more && <span className={`${block}__opens`}><Icon name="chevron-down" size={18} /></span>;
  const mark = tag && <span className={`${block}__tag`} data-v={tag.wire}>{' '}<Tag tone={tag.muted ? 'muted' : tag.tone}>{tag.icon && <span className={`${block}__caution`}><Icon name={tag.icon} size={18} /></span>}{tag.text}{tag.said && <span className="wl-said">, {tag.said}</span>}</Tag></span>;
  // A figure that opens something itself is no part of the button: only the label opens the list then.
  const apart = more && drawn, press = more && { type: 'button' as const, 'data-press': more.press, 'aria-haspopup': 'dialog' as const, 'aria-expanded': more.open, onClick: (e: MouseEvent<HTMLElement>) => more.onPress(e.currentTarget) }, Label = apart ? 'button' : 'span';
  const inside = (
    <>
      {(label || tag) && (
        <Label className={`${block}__label${apart ? ` ${block}__label--press` : ''}`} data-align="label" {...(apart && press)}>
          {icon && <Icon name={icon} size={18} />}
          {label && <span className={`${block}__name`}>{label}</span>}
          {!low && mark}
          {opens}
          {' '}
        </Label>
      )}
      {shown ? (
        <span className={`${block}__figure`} data-align="lead" style={block === 'wl-lead-value' ? atEdge(shown) : kind === 'call' ? atEdges(shown) : undefined}>
          {drawn ? <span className={`${block}__drawn`}>{drawn}</span> : (ROLLS.test(shown) ? <Digits text={shown} still={stale} /> : <span className={`${block}__word`}>{shown}</span>)}
          {unit && <> <span className={`${block}__unit`}>{unit}</span></>}
          {toDeg !== undefined && <span className={`${block}__arrow`} style={{ transform: `rotate(${toDeg}deg)` }}><Icon name="wind-arrow" /></span>}
          {!label && !tag && opens}
          {/* The large figure stands a little to the left, for its letter; this does not. */}
          {was && !stale && <> <span className={`${block}__was`} style={block === 'wl-lead-value' ? { left: `calc(${atEdge(shown).left} * -1)` } : undefined}><span className={`${block}__before`}>{was}</span></span></>}
        </span>
      ) : sign && <span className={`${block}__sign`}>{sign}</span>}
      {low && <span className={`${block}__low`}>{mark}</span>}
      {second && (
        <span className={`${block}__under`} data-v={second.wire} data-whole={second.whole}>
          {' '}{aged && <Icon name="stale" size={18} />}<span className={`${block}__name`}>{second.text}</span>
        </span>
      )}
      {next && (
        <span className="wl-value__next" data-v={next.wire}>
          {' '}<b className="wl-value__frequency">{next.figure}</b>
          {next.icon && <Icon name={next.icon} size={18} />} <span className="wl-value__name">{next.text}</span>
        </span>
      )}
    </>
  );
  const name = [block, kind && `${block}--${kind}`, (second || low) && `${block}--under`, was && shown && !stale && `${block}--was`, more && !apart && `${block}--more`].filter(Boolean).join(' ');
  const said = { ref: its, className: name, 'data-v': wire, 'data-whole': whole || undefined, 'data-state': stale ? 'stale' : shown || !sign ? 'ok' : 'sign' };
  return more && !apart
    ? <button {...said} {...press}>{inside}</button>
    : <div {...said}>{inside}</div>;
}

/** A small figure with its label and unit. One that can't be read is left out, or has its short sign and no figure. */
export function Value(props: ValueProps) {
  return <Reading {...props} block="wl-value" kind={props.call ? 'call' : undefined} />;
}
