import type { Section } from '../flightScreen.ts';
import { BriefingSection } from './BriefingSection.tsx';
import { Icon } from './Icon.tsx';
import { AirportName } from './AirportSuggest.tsx';

export function PrepareSection({ section, onAction, disabled, planWait }: {
  section: Section; onAction: (what: 'useAirports' | 'open' | 'filingRead' | 'read') => void; disabled: boolean;
  /** Why SimBrief may not be read now. */
  planWait?: string | null;
}) {
  if (section.kind === 'briefing') return <BriefingSection briefing={section} />;
  if (section.kind === 'plan') {
    return (
      <section className="wp-plan" aria-labelledby="plan-title">
        <div className="wp-plan__head">
          <h2 className="wp-plan__title" id="plan-title"><Icon name="route" />{section.title}</h2>
          {section.check && <span className="wp-plan__check" data-status="ok"><Icon name="ok" />{section.check}</span>}
        </div>
        {section.warn && <p className="wp-plan__check" data-status="mismatch" role="status"><Icon name="mismatch" />{section.warn}</p>}
        <dl className="wp-plan__facts">
          {section.facts.map((fact) => (
            <div key={fact.name}>
              <dt><Icon name={fact.icon} />{fact.name}</dt>
              <dd>{fact.value}{fact.small && <small>{fact.small}</small>}</dd>
            </div>
          ))}
        </dl>
      </section>
    );
  }
  if (section.kind === 'differ') {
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
  return (
    <section className="wp-loading" aria-labelledby="loading-title">
      <h2 className="wp-loading__title" id="loading-title"><Icon name="hourglass" />{section.title}</h2>
      {section.items.map((item) => (
        <div className="wp-loading__item" key={item.name}>
          <span className="wp-loading__name">
            <span className="wp-icon-tile wp-icon-tile--sm" data-tint={item.tint}><Icon name={item.icon} /></span>{item.name}
          </span>
          <span className="wp-loading__figure">{item.figure}{item.small && <small>{item.small}</small>}</span>
          {item.progress && (
            <div className="wp-progress" data-tone="neutral">
              <div className="wp-progress__track" role="progressbar" aria-label={item.progress.label} aria-valuemin={0} aria-valuemax={100}
                aria-valuenow={item.progress.percent}>
                <svg className="wp-progress__bar" width="100%" height="100%" aria-hidden="true" focusable="false">
                  <rect className="wp-progress__fill-rect" width={`${item.progress.percent}%`} height="100%" />
                </svg>
              </div>
            </div>
          )}
          {item.note && <p className="wp-loading__note">{item.note}{item.plan && <> <span className="wp-vital__flag">plan</span></>}</p>}
        </div>
      ))}
    </section>
  );
}
