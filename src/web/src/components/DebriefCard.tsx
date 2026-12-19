import { Icon } from './Icon.tsx';

export function DebriefCard({ onOpen }: { onOpen: () => void }) {
  return (
    <section className="wp-card wp-card--compact" aria-labelledby="debrief-card">
      <header className="wp-card__header">
        <h2 className="wp-card__title wp-icon-label" id="debrief-card"><Icon name="stage-debrief" />Debrief</h2>
        <span className="wp-card__meta">ready</span>
      </header>
      <p className="wp-card__body">The touchdown, the flown profile and the times.</p>
      <div className="wp-card__footer">
        <button type="button" className="wp-button" onClick={onOpen}><Icon name="chevron-right" />Open debrief</button>
      </div>
    </section>
  );
}
