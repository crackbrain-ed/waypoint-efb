import { useState } from 'react';
import type { AskAction, AskProps } from '../askProps.ts';
import { usePopup } from '../usePopups.ts';
import { Icon } from './Icon.tsx';
import { Ring } from './Reading.tsx';
import { usePhone } from './ScenarioCards.tsx';

/** Every value an ask has to copy, as its name, what is shown and what is copied; null where nobody knows it. */
export const valuesOf = (says: AskProps): [string, string | null, string | null][] => [
  ...(says.copies ?? []).map(([name, value]): [string, string | null, string | null] => [name, value, value]),
  ...(says.facts ?? []).map(([name, shown, copied = shown]): [string, string, string] => [name, shown, copied]),
];

/** The presses of an ask: a single other one stands by itself, more are behind "Other ways"; the filled one is at the right. */
export function Presses({ says, extra = [], down }: { says: AskProps; extra?: AskAction[];
  /** The menu opens under its button: the card has its room over it. */
  down?: boolean }) {
  const popups = usePopup();
  const phone = usePhone();
  const [asked, setAsked] = useState<AskAction | null>(null);
  const open = popups.open === 'ask-ways';
  const primary = says.actions.find((a) => a.primary);
  // Going on without it stands last, a report just before it.
  const rest = [...(says.ways ?? []), ...says.actions.filter((a) => a !== primary)];
  const others = [...rest.filter((a) => a.icon !== 'skipped'), ...extra, ...rest.filter((a) => a.icon === 'skipped')];
  // On the phone the presses lie under the thumb: one that can't be taken back asks once more.
  const press = (a: AskAction) => () => { popups.close(); if (phone && a.again) setAsked(a); else a.go(); };
  const button = (a: AskAction) => (
    <button type="button" key={a.words} className={a === primary ? 'wp-button wp-button--sm wp-button--primary' : 'wp-button wp-button--sm'} disabled={a.disabled} aria-busy={a.reads} onClick={press(a)}>
      {a.reads ? <Ring /> : a.icon && a.icon !== 'skipped' && <Icon name={a.icon} />}{a.words}
    </button>
  );
  const sure = asked && [...others, ...(primary ? [primary] : [])].find((a) => a.words === asked.words);
  if (sure) {
    return (
      <span className="ol-ask__actions" role="group" aria-label={`${sure.words}?`}>
        <span className="ol-ask__see" role="status">{sure.words}? It can&apos;t be taken back.</span>
        <button type="button" className="wp-button wp-button--sm" onClick={() => setAsked(null)}>Go back</button>
        <button type="button" className="wp-button wp-button--sm wp-button--primary" disabled={sure.disabled} onClick={() => { setAsked(null); sure.go(); }}>{sure.words}</button>
      </span>
    );
  }
  if (!primary && others.length === 0) return null;
  return (
    <span className="ol-ask__actions">
      {others.length > 1 ? (
        <span className="wp-anchor">
          <button type="button" className="wp-button wp-button--ghost wp-button--sm" aria-haspopup="menu" aria-expanded={open} aria-controls="ask-ways" onClick={() => popups.toggle('ask-ways')}>
            Other ways<Icon name="chevron-down" />
          </button>
          <span className="wp-menu" role="menu" id="ask-ways" data-side={down ? undefined : 'top'} data-align="end" hidden={!open}>
            {others.map((a) => (
              <button type="button" className="wp-menu__item" role="menuitem" key={a.words} disabled={a.disabled} aria-busy={a.reads} onClick={press(a)}>
                {a.reads ? <Ring /> : <Icon name={a.icon ?? 'check'} />}{a.words}
              </button>
            ))}
          </span>
        </span>
      ) : others.map(button)}
      {primary && button(primary)}
    </span>
  );
}

/** Values the pilot types or pastes elsewhere: each is pressed to copy. A whole form folds behind one press where `folds`. */
export function Copies({ says, folds }: { says: AskProps; folds: boolean }) {
  const [unfolded, setUnfolded] = useState(false);
  const known = valuesOf(says);
  if (known.length === 0) return null;
  const folded = folds && known.length > 3;
  return (
    <>
      {folded && (
        <p className="ol-ask__foldp">
          <button type="button" className="ol-ask__more" aria-expanded={unfolded} onClick={() => setUnfolded(!unfolded)}>
            <Icon name={unfolded ? 'chevron-up' : 'chevron-down'} />{unfolded ? 'Hide the values' : `${known.length} values to copy`}
          </button>
        </p>
      )}
      {(!folded || unfolded) && (
        <div className="ol-ask__copy" role="group" aria-label="Values to copy">
          {known.map(([name, shown, copied]) => (copied === null ? <span key={name}>{name} <b>{says.none ?? 'not on the plan'}</b></span> : (
            <button type="button" key={name} data-copy={copied} aria-label={`Copy ${name[0].toLowerCase()}${name.slice(1)} ${copied}`} onClick={() => says.onCopy?.(copied)}>{name} <b>{shown}</b></button>
          )))}
        </div>
      )}
    </>
  );
}
