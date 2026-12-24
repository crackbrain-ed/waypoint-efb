import { Digits } from './Digits.tsx';
import { Icon } from './Icon.tsx';
import { Tag } from './Tag.tsx';

export interface ValueProps {
  /** The value's id, for the wiring. */
  wire: string;
  label?: string;
  /** Null or left out where a sign stands. Without both nothing is drawn. */
  figure?: string | null;
  unit?: string;
  /** Beside the label. `muted`: what it says is not read. */
  tag?: { wire?: string; text: string; tone?: 'plain' | 'caution'; muted?: boolean };
  /** Before the label: the kind of an ATC station. */
  icon?: string;
  /** `stale`: the last reading, muted, and it does not roll. `sign`: the short word in place of a figure. */
  state?: 'ok' | 'stale' | 'sign';
  sign?: string;
  /** A second line, such as the plan's level under the one flown. */
  under?: { wire?: string; text: string };
  /** Turns the wind's arrow; 0 points up. */
  toDeg?: number;
  /** Makes it a button that opens its list. The list itself is drawn outside the value. `mark` shows the arrow down. */
  more?: { press: string; open: boolean; onPress: () => void; mark?: boolean };
  /** The ATC station to call: its frequency is larger. */
  call?: boolean;
  /** The station after it: its frequency, the sign of its kind, its name and when. */
  next?: { wire?: string; figure: string; icon?: string; text: string };
}

/** What rolls: a number, a time, a level. A code or a word does not. */
const ROLLS = /^(about |FL)?[+-]?\d[\d,.:]*$/;

/** The parts of a small and of the large value. The last visible one is always the last child: the height and the line a row stands on come from it. */
export function Reading({ block, kind, wire, label, figure, unit, tag, icon, state = 'ok', sign, under, toDeg, more, next }: ValueProps & {
  block: 'wl-value' | 'wl-lead-value'; kind?: string;
}) {
  const shown = state === 'sign' ? null : figure || null;
  if (!shown && !sign) return null;
  const inside = (
    <>
      {(label || tag) && (
        <span className={`${block}__label`}>
          {icon && <Icon name={icon} size={18} />}
          {label && <span className={`${block}__name`}>{label}</span>}
          {tag && <span data-v={tag.wire}>{' '}<Tag tone={tag.muted ? 'muted' : tag.tone}>{tag.text}</Tag></span>}
          {' '}
        </span>
      )}
      {shown ? (
        <span className={`${block}__figure`}>
          {ROLLS.test(shown) ? <Digits text={shown} still={state === 'stale'} /> : <span className={`${block}__word`}>{shown}</span>}
          {unit && <> <span className={`${block}__unit`}>{unit}</span></>}
          {toDeg !== undefined && <span className={`${block}__arrow`} style={{ transform: `rotate(${toDeg}deg)` }}><Icon name="wind-arrow" /></span>}
          {more?.mark && <span className={`${block}__arrow`}><Icon name="chevron-down" size={18} /></span>}
        </span>
      ) : <span className={`${block}__sign`}>{sign}</span>}
      {under && <span className={`${block}__under`} data-v={under.wire}> {under.text}</span>}
      {next && (
        <span className="wl-value__next" data-v={next.wire}>
          {' '}<b className="wl-value__frequency">{next.figure}</b>
          {next.icon && <Icon name={next.icon} size={18} />} <span className="wl-value__name">{next.text}</span>
        </span>
      )}
    </>
  );
  const name = [block, kind && `${block}--${kind}`, under && `${block}--under`, more && `${block}--more`].filter(Boolean).join(' ');
  const said = { className: name, 'data-v': wire, 'data-state': shown ? state : 'sign' };
  return more
    ? <button type="button" {...said} data-press={more.press} aria-haspopup="dialog" aria-expanded={more.open} onClick={() => more.onPress()}>{inside}</button>
    : <div {...said}>{inside}</div>;
}

/** A small figure with its label and unit. One that can't be read is left out, or has its short sign and no figure. */
export function Value(props: ValueProps) {
  return <Reading {...props} block="wl-value" kind={props.call ? 'call' : undefined} />;
}
