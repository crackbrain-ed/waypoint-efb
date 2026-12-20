import type { Section } from '../flightScreen.ts';
import { Icon } from './Icon.tsx';
import { AirportName } from './AirportSuggest.tsx';

export function PrepareSection({ section, onAction, disabled, planWait }: {
  section: Section; onAction: (what: 'useAirports' | 'open' | 'filingRead' | 'read') => void; disabled: boolean;
  /** Why SimBrief may not be read now. */
  planWait?: string | null;
}) {
  return (
    <section className="wp-differ" aria-labelledby="differ-title">
      <h2 className="wp-differ__title" id="differ-title"><Icon name="mismatch" />{section.title}</h2>
      <div className="wp-differ__pair">
        {section.sides.map((side) => (
          <div className="wp-differ__side" key={side.label}>
            <span className="wp-differ__label"><Icon name={side.icon} />{side.label}</span>
            {side.plain ? <span className="wp-differ__value">{side.code}</span>
              : <span className="wp-airport"><span className="wp-airport__code">{side.code}</span><AirportName code={side.code} /></span>}
          </div>
        ))}
      </div>
      {section.line && <p className="wp-differ__line">{section.line}</p>}
      {section.actions.length > 0 && (
        <div className="wp-differ__actions">
          {section.actions.map((action) => (action.what === 'read' && planWait ? <span className="wp-read-line__wait" role="status" key="read">{planWait}</span> : (
            <button type="button" className="wp-button" key={action.what} disabled={disabled || action.disabled} onClick={() => onAction(action.what)}>
              <Icon name={action.what === 'open' ? 'external' : action.what === 'read' ? 'refresh' : 'check'} />{action.words}
            </button>
          )))}
        </div>
      )}
    </section>
  );
}
