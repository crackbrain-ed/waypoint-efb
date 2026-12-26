import { useId, type ReactNode } from 'react';
import { AppIcon } from './AppIcon.tsx';
import { Icon } from './Icon.tsx';
import { Tag } from './Tag.tsx';

export interface MoreRow {
  /** The row's id, for the wiring. */
  wire?: string;
  label: string;
  /** Left out where the label says it all. */
  text?: string;
  tag?: string;
  /** What it was before, for a moment after it changed. */
  was?: string;
  /** Makes the whole row a press. `onward`: to another list, so among facts it has the colour of a link. */
  press?: { id: string; onward?: boolean; run: () => void };
  /** It is to be looked at: the tag has the colour, and `icon` stands before the label. `iconSaid`: its name for a screen reader, where no tag says it. */
  tone?: 'caution'; icon?: string; iconSaid?: string;
  /** The sign of the app it is about, before the label. */
  app?: { icon: string; state?: 'dim' | 'lit' | 'failed' };
}

/** Longer than this a text stands under its label: beside it, it would be a narrow column. */
const LONG = 32;

/**
 * The one list "one press away": the facts behind a value or a stop, or all steps of an action. It stands in the panel that opened,
 * beside the value and never in it, and scrolls inside when it is long. It has no title where the panel says it.
 */
export function MoreList({ title, rows, names, actions }: { title?: string; rows: MoreRow[]; /** The names are what is read, as of things to do, and the text beside each is the lesser. */ names?: boolean; actions?: ReactNode }) {
  const id = useId();
  return (
    <div className={actions ? 'wl-more-list wl-more-list--acts' : 'wl-more-list'} data-scroll="" data-names={names || undefined} role={title === undefined ? undefined : 'group'} aria-labelledby={title === undefined ? undefined : id}>
      {title !== undefined && <p className="wl-more-list__title" id={id}>{title}</p>}
      <dl>
        {rows.map((row, i) => (
          <div className="wl-more-list__row" data-long={(row.text?.length ?? 0) > LONG || undefined} key={i}>
            <dt className="wl-more-list__name" data-sign={row.icon || row.app ? '' : undefined}>{row.app && <AppIcon id={row.app.icon} state={row.app.state} />}{row.icon && <Icon name={row.icon} size={18} label={row.iconSaid} />}{row.press ? <button type="button" className="wl-more-list__press" data-press={row.press.id} data-onward={row.press.onward || undefined} onClick={row.press.run}>{row.label}</button> : row.label}</dt>
            <dd className="wl-more-list__text" data-v={row.wire}>{row.text}{row.tag && <>{' '}<Tag tone={row.tone}>{row.tag}</Tag></>}{row.was && <> <span className="wl-more-list__was">{row.was}</span></>}</dd>
          </div>
        ))}
      </dl>
      {actions && <div className="wl-more-list__actions">{actions}</div>}
    </div>
  );
}
