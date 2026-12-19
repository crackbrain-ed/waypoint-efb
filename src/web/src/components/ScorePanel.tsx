import type { ScorePanelText } from '../score.ts';
import { Icon } from './Icon.tsx';
import { HowMeasured } from './Measure.tsx';

export function ScorePanel({ id, panel }: { id: string; panel: ScorePanelText }) {
  return (
    <section className="wp-panel" aria-labelledby={`${id}-title`}>
      <header className="wp-panel__head">
        <div>
          <h2 className="wp-panel__title" id={`${id}-title`}><Icon name={panel.icon} />{panel.title}</h2>
          <p className="wp-panel__sub">{panel.sub}</p>
        </div>
        <div className="wp-panel__tools">
          <HowMeasured id={`measure-${id}`} title={panel.title} measure={panel.measure} label="How scored" />
        </div>
      </header>
      <div className="wp-score" data-state={panel.quiet ? 'parts-only' : undefined}>
        <ol className="wp-score__parts" aria-label="Parts">
          {panel.parts.map((part) => (
            <li className="wp-score__part" data-state={part.points === null ? 'left-out' : undefined}
              data-lost={part.points !== null && Number(part.points) < part.max ? '' : undefined} key={part.name}>
              <span className="wp-score__name">{part.name}</span>
              <span className="wp-score__points">
                {part.points === null ? <><Icon name="unknown" />Left out</> : <>{part.points}<span className="wp-score__max">of {part.max}</span></>}
              </span>
              {/* A short dot meter (design review 18): five dots, so full marks cost little ink and a lost point shows. */}
              <span className="wp-score__meter wp-score__meter--dots" aria-hidden="true">
                {[0, 1, 2, 3, 4].map((i) => <i data-on={part.points !== null && i < Math.round(part.fill / 20) ? '' : undefined} key={i} />)}
              </span>
              <p className="wp-score__why">{part.why}</p>
            </li>
          ))}
        </ol>
        <div className="wp-score__total">
          <span className="wp-score__label">{panel.label}</span>
          <span className="wp-score__number">{panel.number}{panel.of && <span className="wp-score__of">{panel.of}</span>}</span>
          <span className="wp-score__from">{panel.from}</span>
          {panel.cond.length > 0 && (
            <ul className="wp-score__cond" aria-label="Conditions">
              {panel.cond.map((c) => <li key={c.text}><Icon name={c.icon} />{c.text}</li>)}
            </ul>
          )}
        </div>
      </div>
    </section>
  );
}
