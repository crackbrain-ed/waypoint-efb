import { MUTE_LABELS } from '../insights.ts';
import type { NoteText } from '../score.ts';
import type { MuteTopic, Note, NoteTopic } from '../state.ts';
import { usePopup } from '../usePopups.ts';
import { Icon } from './Icon.tsx';

/** "Mute" stands on the thing to try: no note of its topic for a while, the numbers stay. */
function Mute({ topic, onMute }: { topic: MuteTopic; onMute: (topic: MuteTopic, forGood: boolean) => void }) {
  const popups = usePopup();
  const id = `mute-${topic}`;
  const item = (label: string, forGood: boolean) => (
    <button type="button" className="wp-menu__item" role="menuitem" onClick={() => { popups.close(); onMute(topic, forGood); }}>{label}</button>
  );
  return (
    <div className="wp-coach__tools">
      <span className="wp-anchor">
        <button type="button" className="wp-button wp-button--ghost wp-button--sm" aria-haspopup="menu" aria-controls={id}
          aria-expanded={popups.open === id} onClick={() => popups.toggle(id)}>
          <Icon name="mute" />Mute
        </button>
        <div className="wp-menu" id={id} role="menu" aria-label="Mute this topic" data-align="end" hidden={popups.open !== id}>
          <div className="wp-menu__label">{`${MUTE_LABELS[topic]}: the numbers stay`}</div>
          {item('Mute for 30 days', false)}
          {item('Mute for good', true)}
        </div>
      </span>
    </div>
  );
}

const mutable = (topic?: NoteTopic): topic is MuteTopic => topic === 'slowEarlier' || topic === 'descentLate';

export function CoachNote({ kind, note, topic, onMute }: {
  kind: Note['kind']; note: NoteText; topic?: NoteTopic; onMute?: (topic: MuteTopic, forGood: boolean) => void;
}) {
  return (
    <article className="wp-coach" data-kind={kind} aria-labelledby={`coach-${kind}`}>
      <span className="wp-coach__mark"><Icon name={note.icon} /></span>
      <p className="wp-coach__kicker" id={`coach-${kind}`}>{note.kicker}</p>
      {kind === 'try' && mutable(topic) && onMute && <Mute topic={topic} onMute={onMute} />}
      <p className="wp-coach__line">{note.line}</p>
      {note.history && <p className="wp-coach__history">{note.history}</p>}
    </article>
  );
}
