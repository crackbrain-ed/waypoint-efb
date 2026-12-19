import type { Measure as Told } from '../flightScreen.ts';
import { usePopup } from '../usePopups.ts';
import { Icon } from './Icon.tsx';

/** The "How measured" popover: source, age and method. */
export function Measure({ id, title, measure, alignEnd }: { id: string; title: string; measure: Told; alignEnd?: boolean }) {
  const popups = usePopup();
  return (
    <span className="wp-popover wp-measure" role="dialog" aria-label={`How measured: ${title}`} id={id}
      data-align={alignEnd ? 'end' : undefined} hidden={popups.open !== id}>
      <span className="wp-measure__kicker"><Icon name="info" />How measured</span>
      <span className="wp-popover__title">{title}</span>
      <dl className="wp-measure__rows">
        <div><dt>Source</dt><dd>{measure.source}</dd></div>
        {measure.age && (
          <div>
            <dt>Age</dt>
            <dd data-state={measure.stale ? 'stale' : undefined}>{measure.stale && <Icon name="stale" />}{measure.age}</dd>
          </div>
        )}
        <div><dt>Method</dt><dd>{measure.method}</dd></div>
      </dl>
      {measure.footer && <span className="wp-popover__footer">{measure.footer}</span>}
    </span>
  );
}

/** A panel's own "How measured" button with its popover. */
export function HowMeasured({ id, title, measure, label = 'How measured' }: { id: string; title: string; measure: Told; label?: string }) {
  const popups = usePopup();
  return (
    <span className="wp-anchor">
      <button type="button" className="wp-button wp-button--ghost wp-button--sm" aria-expanded={popups.open === id} aria-controls={id}
        onClick={() => popups.toggle(id)}>
        <Icon name="info" />{label}
      </button>
      <Measure id={id} title={title} measure={measure} alignEnd />
    </span>
  );
}
