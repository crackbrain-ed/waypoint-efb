import type { AskItem, AskQueueView } from '../asks.ts';
import { usePopup } from '../usePopups.ts';
import { Icon } from './Icon.tsx';
import { ToolTile } from './ToolTile.tsx';

const state = (item: AskItem) => (item.state === 'closed' ? (item.ask?.state === 'skipped' ? 'Skipped' : 'Done') : item.state === 'current' ? 'Now' : 'Later');
const icon = (item: AskItem) => (item.state === 'closed' ? (item.ask?.state === 'skipped' ? 'skipped' : 'ok') : item.state === 'current' ? 'hand' : 'hourglass');

/**
 * What is still to come, said by who does it (design review 5 and 20): "1 for you later · 4 by wayPoint". The count is the
 * needs-you colour only while something is for the pilot; wayPoint's own steps are neutral.
 */
export function laterWords(later: AskItem[]): { count: number; forYou: boolean; words: string } {
  const mine = later.filter((i) => !i.byWayPoint).length;
  const its = later.length - mine;
  if (mine > 0) return { count: mine, forYou: true, words: its > 0 ? `for you later · ${its} by wayPoint` : 'for you later' };
  return { count: its, forYou: false, words: 'by wayPoint later' };
}

/** The chip of what is still to come, and behind it every ask of the flight in order. */
export function AskQueue({ queue, onBring }: { queue: AskQueueView; onBring: (id: string) => void }) {
  const popups = usePopup();
  if (queue.later.length === 0) return null;
  const open = popups.open === 'ask-queue';
  const chip = laterWords(queue.later);
  return (
    <div className="wp-anchor wp-ask__later">
      <button type="button" className="wp-button wp-button--ghost wp-button--sm" aria-controls="ask-queue" aria-expanded={open}
        onClick={() => popups.toggle('ask-queue')}>
        <span className="wp-ask__later-count" data-for-you={chip.forYou ? '' : undefined}>{chip.count}</span>{chip.words}
      </button>
      <div className="wp-popover wp-ask-queue" role="dialog" aria-label="Asks and steps in this flight" id="ask-queue" data-side="bottom" data-align="end"
        hidden={!open}>
        <span className="wp-popover__title">Asks and steps in this flight</span>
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
    </div>
  );
}
