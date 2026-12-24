import { Fragment } from 'react';
import { approachChart } from '../approachWords.ts';
import type { Measure } from '../flightScreen.ts';
import { verdicts } from '../score.ts';
import type { Debrief } from '../state.ts';
import { Icon } from './Icon.tsx';
import { HowMeasured } from './Measure.tsx';

const MEASURE: Measure = {
  source: "wayPoint's recording of the sim",
  age: 'This flight',
  method: "One sample a second: height above the touchdown point, speed, sink rate, the gear, the flaps as the handle's position number, and the NAV 1 needles where they are received. At 1,000 ft and 500 ft wayPoint looks at speed, sink rate, configuration and path. Speed is judged by its trend and spread, because the aircraft's approach speed can't be read.",
  stale: false,
};

const percent = (n: number) => `${n}%`;

export function ApproachPanel({ debrief }: { debrief: Debrief }) {
  const chart = approachChart(debrief);
  return (
    <section className="wp-panel" aria-labelledby="approach-title">
      <header className="wp-panel__head">
        <div>
          <h2 className="wp-panel__title" id="approach-title"><Icon name="stage-approach" />Approach, from 10 nm</h2>
          <p className="wp-panel__sub">The two gates with a verdict each. Speed is judged by its trend: the aircraft's approach speed can't be read.</p>
        </div>
        <div className="wp-panel__tools"><HowMeasured id="measure-approach" title="Approach" measure={MEASURE} /></div>
      </header>
      <figure className="wp-chart wp-chart--xl">
        <div className="wp-chart__plot">
          <svg className="wp-chart__svg" role="img" aria-label={chart.label} width="100%" height="100%" focusable="false">
            {chart.axis.map((y) => <line className="wp-chart__axis" x1="0%" x2="100%" y1={percent(y)} y2={percent(y)} key={y} />)}
            {chart.grid.map((y) => <line className="wp-chart__grid" x1="0%" x2="100%" y1={percent(y)} y2={percent(y)} key={y} />)}
            <svg className="wp-chart__lines" x="0" y="0" width="100%" height="100%" viewBox="0 0 1000 100" preserveAspectRatio="none">
              {chart.area && <path className="wp-chart__area" data-series="1" d={chart.area} />}
              {chart.height && <path className="wp-chart__line" data-kind="flown" d={chart.height} />}
              {chart.speed && <path className="wp-chart__line" data-series="1" d={chart.speed} />}
              {chart.sink && <path className="wp-chart__line" data-series="1" d={chart.sink} />}
            </svg>
            {chart.ticks.map((t) => (
              <text className="wp-chart__tick" x={percent(t.x)} y={percent(t.y)} dy={t.dy} textAnchor={t.anchor as 'start'} key={`${t.text}-${t.y}`}>{t.text}</text>
            ))}
            {chart.lanes.map((l) => <text className="wp-chart__lane" x={percent(l.x)} y={percent(l.y)} dy={l.dy} key={l.text}>{l.text}</text>)}
            {chart.dots.map((d, i) => (
              <circle className="wp-chart__dot" data-kind={d.gate ? 'now' : undefined} cx={percent(d.x)} cy={percent(d.y)} r="3.5" key={i} />
            ))}
            {chart.notes.map((n, i) => (
              <text className={n.quiet ? 'wp-chart__note wp-chart__note--quiet' : 'wp-chart__note'} x={percent(n.x)} y={percent(n.y)}
                dx={n.dx} dy={n.dy} textAnchor={n.anchor as 'start'} key={i}>
                {n.num && <tspan className="wp-chart__note-num">{n.num}</tspan>}{n.text}
              </text>
            ))}
            {chart.segments.map((s) => (
              <Fragment key={s.x}>
                <rect className="wp-chart__seg" x={percent(s.x)} y="89%" width={percent(s.width)} height="6%" rx="3" />
                {s.name && <text className="wp-chart__seg-name" x={percent(s.x)} y="92%" dx="8" dy="4">{s.name}</text>}
              </Fragment>
            ))}
            {chart.gear && (
              <>
                <svg x={percent(chart.gear.x)} y={percent(chart.gear.y)} width="1" height="1" overflow="visible">
                  <path className="wp-chart__best" d="M0-1-5-9H5Z" />
                </svg>
                <text className="wp-chart__note" x={percent(chart.gear.x)} y={percent(chart.gear.y)} dx="9" dy="-4">Gear down</text>
              </>
            )}
            {chart.gates.map((g) => (
              <Fragment key={g.label}>
                <line className="wp-chart__gate" x1={percent(g.x)} x2={percent(g.x)} y1="2.5%" y2="95%" />
                <text className="wp-chart__note" x={percent(g.x)} y="1%" textAnchor="middle">{g.label}</text>
              </Fragment>
            ))}
          </svg>
        </div>
        <ul className="wp-legend">
          <li className="wp-legend__item">
            <svg className="wp-legend__swatch" viewBox="0 0 24 16" aria-hidden="true" focusable="false">
              <path className="wp-chart__line" data-kind="flown" d="M1 8H23" />
            </svg>Flown
          </li>
          <li className="wp-legend__item">
            <svg className="wp-legend__swatch" viewBox="0 0 24 16" aria-hidden="true" focusable="false">
              <circle className="wp-chart__dot" data-kind="now" cx="12" cy="8" r="4.5" />
            </svg>At a gate
          </li>
          <li className="wp-legend__item">
            <svg className="wp-legend__swatch" viewBox="0 0 24 16" aria-hidden="true" focusable="false">
              <path className="wp-chart__gate" d="M12 0V16" />
            </svg>Gate
          </li>
        </ul>
      </figure>
      <div className="wp-verdicts">
        {verdicts(debrief).map((v) => (
          <section className="wp-verdict" data-stable={v.stable ? '' : undefined} key={v.heading}>
            <h3 className="wp-verdict__head"><span className="wp-gates__light" aria-hidden="true" />{v.heading}</h3>
            <dl className="wp-verdict__list">
              {v.rows.map((row) => (
                <div key={row.name}>
                  <dt>{row.name}</dt>
                  <dd data-off={row.off ? '' : undefined}>{row.text}</dd>
                </div>
              ))}
            </dl>
          </section>
        ))}
      </div>
    </section>
  );
}
