import type { AtcMessage } from '../state.ts';
import { formatTime } from '../viewModel.ts';

/** What controllers sent the pilot, the newest first. The texts are theirs, shown as sent. */
export function AtcCard({ messages, disabled, onClear }: { messages: AtcMessage[]; disabled: boolean; onClear: () => void }) {
  return (
    <section className="wp-card wp-card--compact wp-atc" aria-labelledby="atc-title">
      <div className="wp-card__header">
        <h2 className="wp-card__title" id="atc-title">ATC is calling you</h2>
        <button type="button" className="wp-button wp-button--ghost wp-button--sm" disabled={disabled} onClick={onClear}>Clear</button>
      </div>
      <ol className="wp-atc__list" aria-live="polite">
        {messages.map((m) => (
          <li className="wp-atc__item" key={m.n}>
            <p className="wp-atc__from">{[m.kind === 'selcal' ? `SELCAL from ${m.from}` : m.from, m.frequency, formatTime(m.at)].filter(Boolean).join(' · ')}</p>
            {m.text && <p className="wp-atc__text">{m.text}</p>}
          </li>
        ))}
      </ol>
    </section>
  );
}
