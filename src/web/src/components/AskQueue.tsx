import type { AskItem, AskQueueView } from '../asks.ts';
import { usePopup } from '../usePopups.ts';
import { Icon } from './Icon.tsx';
import { ToolTile } from './ToolTile.tsx';

/** The word beside the mark. A check is the word "done": it stands alone and only a screen reader hears it. */
const state = (item: AskItem) => (item.state === 'closed' ? (item.ask?.state === 'skipped' ? 'Skipped' : <span className="wp-visually-hidden">Done</span>)
  : item.state === 'current' ? 'Now' : 'Later');
const icon = (item: AskItem) => (item.state === 'closed' ? (item.ask?.state === 'skipped' ? 'skipped' : 'ok') : item.state === 'current' ? 'hand' : 'hourglass');

/** What waits behind the card, said by who does it: "1 more for you". */
export function laterWords(later: AskItem[]): { count: number; forYou: boolean; words: string } {
  const mine = later.filter((i) => !i.byWayPoint).length;
  return mine > 0 ? { count: mine, forYou: true, words: 'more for you' } : { count: later.length, forYou: false, words: 'more by wayPoint' };
}

/** On the card: how many more there are, and the way to their list. */
export function MoreAsks({ queue }: { queue: AskQueueView }) {
  const popups = usePopup();
  if (queue.later.length === 0) return null;
  const { count, forYou, words } = laterWords(queue.later);
  return (
    <button type="button" className="ol-ask__more" aria-haspopup="dialog" aria-expanded={popups.open === 'ask-queue'} aria-controls="ask-queue" onClick={() => popups.toggle('ask-queue')}>
      <span className="wp-ask__later-count" data-for-you={forYou ? '' : undefined}>{count}</span>{words}
    </button>
  );
}

/** Every ask of the flight in order. `over` the card, or under More while there is none. */
export function AskList({ queue, onBring, over, why }: {
  queue: AskQueueView; onBring: (id: string) => void; over?: boolean;
  /** Why none of them is raised now. */
  why?: string | null;
}) {
  const popups = usePopup();
  return (
      <div className="wp-popover wp-ask-queue" role="dialog" aria-label="Asks and steps in this flight" id="ask-queue" data-side={over ? 'top' : 'bottom'} data-align={over ? undefined : 'end'}
        hidden={popups.open !== 'ask-queue'}>
        <span className="wp-popover__title">Asks and steps in this flight</span>
        {why && <p className="wp-popover__body">{why}</p>}
        <ol className="wp-ask-queue__list">
          {queue.items.map((item) => {
            const cells = (
              <>
                <ToolTile id={item.tool} icon={item.icon} tint={item.tint} size="xs" />
                <span className="wp-ask-queue__text">
                  <span className="wp-ask-queue__title">{item.title}</span>
                  <span className="wp-ask-queue__when">{item.state === 'later' ? `${item.when} · ${item.byWayPoint ? 'by wayPoint' : 'for you'}` : item.when}</span>
                </span>
                <span className="wp-ask-queue__close"><Icon name={icon(item)} />{state(item)}</span>
              </>
            );
            return (
              <li className="wp-ask-queue__item" data-state={item.state} key={item.id}>
                {item.state === 'later' ? (
                  // The whole row brings the ask forward.
                  <button type="button" className="wp-ask-queue__row" aria-label={`Bring forward: ${item.title}`}
                    onClick={() => { onBring(item.id); popups.close(); }}>{cells}</button>
                ) : <div className="wp-ask-queue__row">{cells}</div>}
              </li>
            );
          })}
        </ol>
      </div>
  );
}
