import type { ReactNode } from 'react';
import { Icon } from './Icon.tsx';
import { Ring, Status } from './Reading.tsx';
import { usePopup } from '../usePopups.ts';
import { ToolTile } from './ToolTile.tsx';

export interface AskAction { words: string; go: () => void;
  /** The thing to do now: filled. One of an ask's buttons at most; all of them are the same size. */
  primary?: boolean; icon?: string; disabled?: boolean;
  /** The read it starts is under way: the ring stands in the icon's place. */
  reads?: boolean }

/** A value's name, what is shown, and what is copied when that is not what is shown. */
export type Fact = [name: string, shown: string, copied?: string];

export interface AskProps {
  /** The tool the ask is at, for its picture. */
  tool: string;
  /** Words that tick, after the title and not read out. */
  count?: string;
  id?: string; seen?: boolean; title: string; icon: string; tint: string; once?: string; line: ReactNode; values?: [string, string][];
  /** Values the pilot types into another page: each is pressed to copy. */
  facts?: Fact[];
  remind?: string;
  /** wayPoint is at it and the pilot waits: no mark that something is wanted. */
  waits?: boolean;
  /** wayPoint reads or works in its own window: the ring stands before the line. */
  reads?: boolean;
  /** The line counts down by itself. */
  ticks?: boolean;
  /** Escalated: amber, with the mismatch icon in the title. */
  tone?: 'warning';
  /** The moment that raised the ask, in front of its line. */
  when?: string;
  /** Values the pilot pastes elsewhere; one that isn't known has no press. */
  copies?: [string, string | null][];
  /** What stands for one that isn't known. */
  none?: string; onCopy?: (text: string) => void;
  close?: string; closeIcon?: string; actions: AskAction[];
  /** Other ways to the same end, behind one press. */
  ways?: AskAction[];
  /** A countdown before wayPoint acts by itself: its ring stands before the buttons. */
  ring?: ReactNode;
}

/** Everything but the filled button: a single other press stands by itself, more are behind "Other ways". */
export function Ways({ items, className }: { items: AskAction[]; className: string }) {
  const popups = usePopup();
  const open = popups.open === 'ask-ways';
  if (items.length === 0) return null;
  if (items.length === 1) return <button type="button" className="wp-button wp-button--ghost wp-button--lg" disabled={items[0].disabled} aria-busy={items[0].reads} onClick={items[0].go}>{items[0].reads && <Ring />}{items[0].words}</button>;
  return (
    <div className={className}>
      <button type="button" className="wp-button wp-button--ghost wp-button--lg" aria-haspopup="menu" aria-expanded={open} aria-controls="ask-ways"
        onClick={() => popups.toggle('ask-ways')}>Other ways<Icon name="chevron-down" /></button>
      <div className="wp-menu" role="menu" id="ask-ways" hidden={!open}>
        {items.map((a) => (
          <button type="button" className="wp-menu__item" role="menuitem" key={a.words} disabled={a.disabled} aria-busy={a.reads} onClick={() => { popups.close(); a.go(); }}>
            {a.reads ? <Ring /> : <Icon name={a.icon ?? (a === items.at(-1) ? 'skipped' : 'check')} />}{a.words}
          </button>
        ))}
      </div>
    </div>
  );
}

/** One ask in the bar: what only the pilot can do, how wayPoint will know, and the presses that go with it. */
export function AskBar({ tool, id, seen = true, title, count, icon, tint, once, line, values, facts, remind, waits, reads, ticks, tone, when, copies, none = 'not on the plan', onCopy, close, closeIcon = 'eye', actions, ways = [], ring }: AskProps) {
  const says = <>{when && <><span className="wp-ask__when">{when}</span> </>}{once && <><b className="wp-ask__once">{once}</b> </>}{line}</>;
  return (
    <section className="wp-ask" data-close={seen ? 'seen' : 'done'} data-tone={tone} aria-labelledby={id}>
      <ToolTile id={tool} icon={icon} tint={tint} className="wp-ask__tile">
        {!waits && <span className="wp-tile-badge" data-status="needs-you"><Icon name="hand" /></span>}
      </ToolTile>
      <div className="wp-ask__body">
        <h2 className="wp-ask__title" id={id}>{tone === 'warning' && <Icon name="mismatch" />}{title}{count && <span aria-hidden="true">{count}</span>}</h2>
        <p className="wp-ask__line">
          <Status reads={reads} ticks={ticks} as="span">{says}</Status>
          {values && (
            <span className="wp-ask__values" role="group" aria-label="wayPoint will fill in">
              {values.map(([name, value]) => <span className="wp-ask__fact" key={name}><span>{name}</span><b>{value}</b></span>)}
            </span>
          )}
          {facts && (
            <span className="wp-ask__values" role="group" aria-label="Values to copy">
              {facts.map(([name, value, copied = value]) => (
                <button type="button" className="wp-ask__fact" key={name} aria-label={`Copy ${name} ${copied}`} onClick={() => onCopy?.(copied)}>
                  <span>{name}</span><b>{value}</b>
                </button>
              ))}
            </span>
          )}
          {copies && (
            <span className="wp-ask__values">
              {copies.map(([name, value]) => (value === null
                ? <span className="wp-ask__fact" key={name}><span>{name}</span><b>{none}</b></span>
                : (
                  <button type="button" className="wp-ask__value" data-copy={value} aria-label={`Copy ${name.toLowerCase()} ${value}`} key={name}
                    onClick={() => onCopy?.(value)}>
                    <span className="wp-ask__value-label">{name}</span>
                    <span className="wp-ask__value-text">{value}</span>
                    <Icon name="copy" />
                  </button>
                )))}
            </span>
          )}
          {close && <span className="wp-ask__close"><Icon name={closeIcon} />{close}</span>}
          {remind && <span className="wp-ask__remind"><Icon name="info" />{remind}</span>}
        </p>
      </div>
      <div className="wp-ask__actions">
        {ring}
        <Ways items={ways} className="wp-anchor" />
        {actions.map((action) => (
          <button type="button" key={action.words} disabled={action.disabled} aria-busy={action.reads} onClick={action.go}
            className={action.primary ? 'wp-button wp-button--primary wp-button--lg' : 'wp-button wp-button--lg'}>
            {action.reads ? <Ring /> : action.icon && <Icon name={action.icon} />}{action.words}
          </button>
        ))}
      </div>
    </section>
  );
}
