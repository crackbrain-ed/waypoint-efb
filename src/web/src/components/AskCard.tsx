import { useEffect, useLayoutEffect, useRef, useState, type MouseEvent, type ReactNode } from 'react';
import { Icon } from './Icon.tsx';
import { Status } from './Reading.tsx';
import type { AskProps } from '../askProps.ts';
import { usePlanAsk, type PlanAskInput } from '../usePlanAsk.ts';
import { Copies, Presses } from './AskPresses.tsx';
import { usePhone } from './ScenarioCards.tsx';
import { ToolTile } from './ToolTile.tsx';

/** A card that has just come takes no press from a pointer already on its way down. */
const GUARD_MS = 400;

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
        <Status reads={says.reads} ticks={says.ticks} className="ol-ask__line">{says.when && <><b>{says.when}</b> </>}{says.line}</Status>
      )}
      {says.remind && <p className="ol-ask__line">{says.remind}</p>}
      {says.values && <p className="ol-ask__line">{says.values.map(([name, value]) => `${name} ${value}`).join(' · ')}</p>}
      <Copies says={says} folds={!phone} />
      <div className="ol-ask__foot">
        {says.close && <span className="ol-ask__see"><Icon name={says.closeIcon ?? 'eye'} />{says.close}</span>}
        {more}
        <Presses says={says} />
      </div>
    </aside>
  );
}

/** The core's ask on the card: its words and presses come from the same place as on the ticket. */
export const PlanAskCard = ({ more, ...input }: PlanAskInput & { more?: ReactNode }) => <AskCard says={usePlanAsk(input)} more={more} />;

/** Says a new ask once, politely; a countdown at once. It stays mounted, or nothing of it would be read out. */
export function AskSaid({ id, words, now }: { id: string | null; words: string; now: boolean }) {
  const [said, setSaid] = useState<{ id: string | null; of: string; words: string; now: boolean }>({ id: null, of: '', words: '', now: false });
  useEffect(() => {
    if (said.id !== id) setSaid({ id, of: words, words, now });
    // The same ask in other words: not read out again, and what was said is no longer true.
    else if (said.words && said.of !== words) setSaid({ ...said, words: '' });
  });
  return <p className="wp-visually-hidden" aria-live={said.now ? 'assertive' : 'polite'}>{said.words}</p>;
}
