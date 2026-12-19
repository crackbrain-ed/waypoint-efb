import type { Briefing } from '../network.ts';
import { Icon } from './Icon.tsx';

/** What is worth knowing before connecting, from public data only. */
export function BriefingSection({ briefing }: { briefing: Briefing }) {
  const { runway, squawk, online } = briefing;
  return (
    <section className="wp-briefing" aria-labelledby="briefing-title">
      <div className="wp-briefing__head">
        <h2 className="wp-briefing__title" id="briefing-title"><Icon name="clipboard" />Briefing before you connect</h2>
        <p className="wp-briefing__sub">{briefing.sub}</p>
      </div>
      <div className="wp-briefing__body">
        <div className="wp-briefing__rwy">
          <div className="wp-briefing__rwy-text">
            <span className="wp-briefing__k">{runway.label}</span>
            <span className="wp-briefing__v">
              {runway.value ?? "Can't tell"}
              {runway.badge && <span className="wp-badge">{runway.badge}</span>}
              {runway.plan && <span className="wp-vital__flag">plan</span>}
            </span>
            {runway.line && <p>{runway.line}</p>}
          </div>
        </div>
        <dl className="wp-briefing__facts">
          <div>
            <dt><Icon name="radio" />Squawk</dt>
            <dd>{squawk.code}<small>{squawk.note}</small></dd>
          </div>
        </dl>
        <div className="wp-briefing__online">
          <h3 className="wp-briefing__k">{online.title}</h3>
          {online.empty ? <p className="wp-briefing__none">{online.empty}</p> : (
            <ul>
              {online.rows.map((row) => (
                <li key={`${row.name} ${row.frequency}`}><span>{row.name}</span><span className="wp-briefing__freq">{row.frequency}</span></li>
              ))}
            </ul>
          )}
        </div>
      </div>
    </section>
  );
}
