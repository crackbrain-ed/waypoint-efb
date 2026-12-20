import { useEffect, useLayoutEffect, useRef, useState, type MouseEvent, type ReactNode } from 'react';
import { Icon } from './Icon.tsx';
import { Ring } from './Reading.tsx';
import type { AskAction, AskProps } from './AskBar.tsx';
import { usePhone } from './ScenarioCards.tsx';
import { ToolTile } from './ToolTile.tsx';
import { usePopup } from '../usePopups.ts';

/** A card that has just come takes no press from a pointer already on its way down. */
const GUARD_MS = 400;

/** The presses at the foot: a single other one stands by itself, more are behind "Other ways"; the filled one is at the right. */
function Presses({ says }: { says: AskProps }) {
  const popups = usePopup();
  const open = popups.open === 'ask-ways';
  const primary = says.actions.find((a) => a.primary);
  const others = [...(says.ways ?? []), ...says.actions.filter((a) => a !== primary)];
  const button = (a: AskAction) => (
    <button type="button" key={a.words} className={a === primary ? 'wp-button wp-button--sm wp-button--primary' : 'wp-button wp-button--sm'} disabled={a.disabled} aria-busy={a.reads} onClick={a.go}>
      {a.reads ? <Ring /> : a.icon && <Icon name={a.icon} />}{a.words}
    </button>
  );
  if (!primary && others.length === 0) return null;
  return (
    <span className="ol-ask__actions">
      {others.length > 1 ? (
        <span className="wp-anchor">
          <button type="button" className="wp-button wp-button--ghost wp-button--sm" aria-haspopup="menu" aria-expanded={open} aria-controls="ask-ways" onClick={() => popups.toggle('ask-ways')}>
            Other ways<Icon name="chevron-down" />
          </button>
          <span className="wp-menu" role="menu" id="ask-ways" data-side="top" data-align="end" hidden={!open}>
            {others.map((a) => (
              <button type="button" className="wp-menu__item" role="menuitem" key={a.words} disabled={a.disabled} aria-busy={a.reads} onClick={() => { popups.close(); a.go(); }}>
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

/**
 * The one ask of the flight, at the window's corner. It gets all it says and knows nothing of the page. It never takes the
 * focus: F6 goes into it and back, and where the focus was in it as it goes, it returns to where it came from.
 */
export function AskCard({ says, more }: {
  says: AskProps;
  /** The asks behind this one. */
  more?: ReactNode;
}) {
  const card = useRef<HTMLElement>(null);
  const since = useRef(Date.now());
  const from = useRef<HTMLElement | null>(null);
  const within = useRef(false);
  const phone = usePhone();
  const [unfolded, setUnfolded] = useState(false);
  const known: [string, string | null, string | null][] = [
    ...(says.copies ?? []).map(([name, value]): [string, string | null, string | null] => [name, value, value]),
    ...(says.facts ?? []).map(([name, shown, copied = shown]): [string, string, string] => [name, shown, copied]),
  ];
  // Two values to paste stand open; a whole form folds on the PC.
  const folds = !phone && known.length > 3;
  const id = says.id ?? 'ask-title';

  const back = () => {
    const to = from.current?.isConnected ? from.current : document.querySelector<HTMLElement>('main h1');
    to?.focus();
  };
  useEffect(() => {
    const key = (event: KeyboardEvent) => {
      if (event.key !== 'F6' || !card.current || card.current.closest('[inert]')) return;
      event.preventDefault();
      if (card.current.contains(document.activeElement)) return back();
      from.current = document.activeElement instanceof HTMLElement && document.activeElement !== document.body ? document.activeElement : null;
      card.current.querySelector<HTMLElement>('button:not([disabled])')?.focus();
    };
    document.addEventListener('keydown', key);
    return () => document.removeEventListener('keydown', key);
  }, []);
  useLayoutEffect(() => () => { if (within.current) back(); }, []);

  const guard = (event: MouseEvent) => {
    // A press from the keyboard has no pointer behind it.
    if (event.detail > 0 && Date.now() - since.current < GUARD_MS) { event.preventDefault(); event.stopPropagation(); }
  };
  const quiet = says.waits && !says.actions.length && !says.ways?.length;
  return (
    <aside className="ol-ask" ref={card} data-tone={says.tone === 'warning' ? 'warning' : quiet ? 'info' : 'needs-you'} data-close={(says.seen ?? true) ? 'seen' : 'done'}
      role="region" aria-labelledby={id} onClickCapture={guard}
      onFocusCapture={() => { within.current = true; }} onBlurCapture={(e) => { within.current = !!card.current?.contains(e.relatedTarget as Node | null); }}>
      <div className="ol-ask__head">
        <ToolTile id={says.tool} icon={says.icon} tint={says.tint} size="sm" />
        <h2 className="ol-ask__title" id={id}>{says.tone === 'warning' && <Icon name="mismatch" />}{says.title}</h2>
        {says.seconds != null && <span className="ol-ask__ring" role="timer" aria-label={`${says.seconds} seconds left`}>{says.seconds}</span>}
      </div>
      {(says.line || says.when) && (
        <p className={says.reads ? 'ol-ask__line wp-reading' : 'ol-ask__line'}>{says.reads && <Ring />}<span>{says.when && <><b>{says.when}</b> </>}{says.line}</span></p>
      )}
      {says.remind && <p className="ol-ask__line">{says.remind}</p>}
      {says.values && <p className="ol-ask__line">{says.values.map(([name, value]) => `${name} ${value}`).join(' · ')}</p>}
      {folds && (
        <p className="ol-ask__foldp">
          <button type="button" className="ol-ask__more" aria-expanded={unfolded} onClick={() => setUnfolded(!unfolded)}>
            <Icon name={unfolded ? 'chevron-up' : 'chevron-down'} />{unfolded ? 'Hide the values' : `${known.length} values to copy`}
          </button>
        </p>
      )}
      {known.length > 0 && (!folds || unfolded) && (
        <div className="ol-ask__copy" role="group" aria-label="Values to copy">
          {known.map(([name, shown, copied]) => (copied === null ? <span key={name}>{name} <b>{says.none ?? 'not on the plan'}</b></span> : (
            <button type="button" key={name} data-copy={copied} aria-label={`Copy ${name} ${copied}`} onClick={() => says.onCopy?.(copied)}>{name} <b>{shown}</b></button>
          )))}
        </div>
      )}
      <div className="ol-ask__foot">
        {says.close && <span className="ol-ask__see"><Icon name={says.closeIcon ?? 'eye'} />{says.close}</span>}
        {more}
        <Presses says={says} />
      </div>
    </aside>
  );
}

/** Says a new ask once, politely; a countdown at once. It stays mounted, or nothing of it would be read out. */
export function AskSaid({ says, id }: { says: AskProps | null; id: string | null }) {
  const [said, setSaid] = useState<{ id: string | null; words: string; now: boolean }>({ id: null, words: '', now: false });
  useEffect(() => {
    if (said.id === id) return;
    setSaid({ id, words: says ? [says.title, typeof says.line === 'string' ? says.line : null].filter(Boolean).join('. ') : '', now: says?.seconds != null });
  });
  return <p className="wp-visually-hidden" aria-live={said.now ? 'assertive' : 'polite'}>{said.words}</p>;
}
