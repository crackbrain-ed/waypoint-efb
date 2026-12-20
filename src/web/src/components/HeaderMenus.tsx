import type { ReactNode } from 'react';
import { laterWords } from './AskQueue.tsx';
import type { AskQueueView } from '../asks.ts';
import { readingWords } from '../reading.ts';
import { usePopup } from '../usePopups.ts';
import { Icon } from './Icon.tsx';
import { Ring } from './Reading.tsx';

export interface MoreActions {
  onRecord: ((from: HTMLElement) => void) | null;
  onCancel: (() => void) | null; onEnd: (() => void) | null;
  /** While Dispatch runs: to the page where the start order is kept. */
  onFlows: (() => void) | null;
}

/** More, beside Apps: the asks of this flight, its record, and the ways out of it. */
export function MoreMenu({ onRecord, onCancel, onEnd, onFlows, queue, count, list }: MoreActions & {
  queue: AskQueueView | null;
  /** The asks no card shows are counted on the button. */
  count: boolean;
  /** Their list, where no card holds it. */
  list: ReactNode;
}) {
  const popups = usePopup();
  const open = popups.open === 'more';
  const asks = !!queue?.items.length;
  if (!onRecord && !onCancel && !onEnd && !asks) return null;
  const waiting = count && queue?.later.length ? laterWords(queue.later) : null;
  const button = (e: HTMLElement) => e.closest('.wp-anchor')!.querySelector<HTMLElement>('[aria-controls="more"]')!;
  return (
    <span className="wp-anchor">
      <button type="button" className="wp-button wp-button--ghost wp-button--sm ol-more" aria-haspopup="dialog" aria-expanded={open || (!!list && popups.open === 'ask-queue')} aria-controls="more"
        onClick={() => (popups.open === 'ask-queue' && list ? popups.close() : popups.toggle('more'))}>
        <Icon name="more" /><span>More</span>
        {waiting && <span className="wp-ask__later-count" data-for-you={waiting.forYou ? '' : undefined} aria-label={`${waiting.count} ${waiting.words}`}>{waiting.count}</span>}
      </button>
      <div className="wp-menu ol-more__menu" role="dialog" aria-label="More" id="more" hidden={!open}>
        {asks && <button type="button" className="wp-menu__item" aria-haspopup="dialog" aria-expanded={popups.open === 'ask-queue'} aria-controls="ask-queue" onClick={() => popups.toggle('ask-queue')}><Icon name="list" />Asks and steps in this flight</button>}
        {onRecord && <button type="button" className="wp-menu__item" onClick={(e) => onRecord(button(e.currentTarget))}><Icon name="stages" />Flight record</button>}
        {onFlows && <button type="button" className="wp-menu__item" onClick={onFlows}><Icon name="flows" />Change the start order in Flows</button>}
        {(onCancel || onEnd) && <hr className="wp-menu__separator" />}
        {onCancel && <button type="button" className="wp-menu__item wp-menu__item--danger" onClick={onCancel}><Icon name="x" />Cancel this flight</button>}
        {onEnd && <button type="button" className="wp-menu__item wp-menu__item--danger" onClick={onEnd}><Icon name="stopped" />End this flight</button>}
      </div>
      {list}
    </span>
  );
}

export interface NetworkActions {
  /** Null while the flight can't be opened on VATSIM Radar. */
  onTrack: (() => void) | null;
  onLeave: (() => void) | null;
  /** Set while the pilot stays off VATSIM after the connection ended. */
  onBack: (() => void) | null;
}

/** The network as a state with what can be done about it, and one word while wayPoint is at it. */
export function NetworkMenu({ status, icon, words, word, onTrack, onLeave, onBack, away, early }: NetworkActions & {
  /** The flight has not reached cruise yet. */
  early: boolean;
  status: string; icon: string; words: ReactNode; word: string | null; away: boolean;
}) {
  const popups = usePopup();
  const open = popups.open === 'network';
  const act = (go: () => void) => () => { popups.close(); go(); };
  // Only what reads has the reading ring; everything else wayPoint does is the plain word.
  const reads = word === readingWords('markOnline') || word === readingWords('markPlan');
  return (
    <span className="wp-anchor">
      <button type="button" className="wp-badge wp-flight-header__network ol-net" data-status={status} aria-haspopup="menu" aria-expanded={open} aria-controls="network" onClick={() => popups.toggle('network')}>
        <Icon name={icon} />{words}
        {word && <span className="ol-net__word">{reads ? <Ring /> : <Icon name="loader" />}{word}</span>}
        <Icon name="chevron-down" />
      </button>
      {/* Nothing inside a button is read out as it changes. */}
      <span className="wp-visually-hidden" role="status">{word}</span>
      <div className="wp-menu ol-net__menu" role="menu" id="network" hidden={!open}>
        {onTrack && <button type="button" className="wp-menu__item" role="menuitem" onClick={act(onTrack)}><Icon name="external" />Track on VATSIM Radar</button>}
        {onBack && <button type="button" className="wp-menu__item" role="menuitem" onClick={act(onBack)}><Icon name="globe" />Reconnect</button>}
        {!away && (
          <button type="button" className="wp-menu__item" role="menuitem" disabled={!onLeave} onClick={onLeave ? act(onLeave) : undefined}>
            <Icon name="headset" /><span>Step away from VATSIM{!onLeave && early && <small>Available in cruise</small>}</span>
          </button>
        )}
      </div>
    </span>
  );
}
