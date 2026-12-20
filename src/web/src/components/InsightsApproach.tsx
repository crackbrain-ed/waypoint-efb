// "Approach, in depth" (design 18, frame 2): the last ten approaches on one axis.
import { useEffect, useState } from 'react';
import { gatesText, lanes, oneType } from '../approaches.ts';
import { dayText, measure, plural } from '../insights.ts';
import type { ApproachesView, Insights } from '../state.ts';
import { HowMeasured } from './Measure.tsx';
import { Icon } from './Icon.tsx';
import { gateSaid, gateState } from './InsightsHome.tsx';
import { Panel, type Sub } from './InsightsShell.tsx';
import { Reading } from './Reading.tsx';

const pc = (n: number) => `${n}%`;
const Both = ({ wide, narrow }: { wide: string; narrow: string }) => <><span className="ix-wide">{wide}</span><span className="ix-narrow">{narrow}</span></>;

function Lanes({ view, flown }: { view: Insights; flown: ApproachesView }) {
  const chart = lanes(flown.approaches, view.today);
  const before = flown.approaches.length - 1;
  const newest = chart.name === 'Tonight' || chart.name === 'Last night' ? chart.name.toLowerCase() : chart.name;
  return (
    <Panel id="lanes" title="Is your approach repeatable?" icon="stage-approach"
      sub={before ? `${plural(flown.approaches.length, 'approach', 'approaches')} on one axis. Where the lines meet early, you are settled early.` : 'One approach so far. The next ones are drawn over it.'}>
      <div className="ix-lanes">
        <div className="ix-gates" aria-hidden="true">{chart.gates.map((g) => <span style={{ left: pc(g.x) }} key={g.label}>{g.label}</span>)}</div>
        <figure className="ix-lane" role="img" aria-label={chart.label}>
          <figcaption>Height against a 3 degree path<i>geometric, to your touchdown point</i></figcaption>
          <div className="ix-lane__plot">
            <svg className="ix-lane__svg" viewBox="0 0 100 100" preserveAspectRatio="none" aria-hidden="true" focusable="false">
              <rect className="ix-lane__zone" x="0" width="100" y={chart.zone.y} height={chart.zone.height} />
              <line className="ix-lane__zero" x1="0" x2="100" y1="50" y2="50" />
              {chart.gates.map((g) => <line className="ix-lane__gate" x1={g.x} x2={g.x} y1="0" y2="100" key={g.label} />)}
              {chart.old.map((d, i) => <path className="ix-lane__old" d={d} key={i} />)}
              {chart.now && <path className="ix-lane__now" d={chart.now} />}
            </svg>
            <span className="ix-lane__tick" style={{ top: 0 }}>+200 ft</span><span className="ix-lane__tick" style={{ top: '50%' }}>on path</span><span className="ix-lane__tick" style={{ top: '100%' }}>-200 ft</span>
            {chart.say && <span className="ix-lane__say" style={{ left: pc(chart.say.x), top: pc(chart.say.y) }}>{chart.say.text}</span>}
          </div>
        </figure>
        <div className="ix-config" role="img" aria-label={chart.configuration}>
          {chart.segments.map((s, i, all) => (
            <span style={{ marginLeft: pc(+Math.max(0, s.x - (i ? all[i - 1].x + all[i - 1].width : 0)).toFixed(2)), width: pc(s.width) }} key={s.x}>
              {s.width >= 18 ? <Both wide={`Flaps position ${s.position}`} narrow={`F${s.position}`} /> : s.width >= 5 ? `F${s.position}` : ''}
            </span>
          ))}
          {chart.gear !== null && <b style={{ left: pc((10 - chart.gear) * 10) }}><Icon name="arrow-down" />Gear</b>}
          {chart.usualFlaps !== null && <em style={{ left: pc((10 - chart.usualFlaps) * 10) }}><Both wide="your usual landing flaps" narrow="usual" /></em>}
        </div>
        <div className="ix-nm" aria-hidden="true"><span>10 nm</span><span>8</span><span>6</span><span>4</span><span>2</span><span>Runway</span></div>
      </div>
      <ul className="wp-legend">
        <li className="wp-legend__item"><span className="ix-line-key ix-line-key--now" />{chart.name}</li>
        {before > 0 && <li className="wp-legend__item"><span className="ix-line-key" />{before === 1 ? 'The one before' : `Your ${before} before`}</li>}
        <li className="wp-legend__item"><span className="ix-key ix-key--zone" />Settled</li>
        <li className="wp-legend__item"><span className="ix-line-key ix-line-key--gate" />Gate</li>
      </ul>
      {chart.missing.length > 0 && <p className="wp-panel__reason">{`Not drawn for ${newest}. ${chart.missing.join(' ')}`}</p>}
    </Panel>
  );
}

function Side({ view, flown }: { view: Insights; flown: ApproachesView }) {
  const { reads } = lanes(flown.approaches, view.today);
  const rows = view.logbook.slice(0, 20);
  return (
    <div className="wp-page__stack">
      <Panel id="reads" title="What it shows" icon="eye" tight>
        {reads.length ? (
          <ul className="ix-reads">
            {reads.map((r) => <li data-kind={r.kind} key={r.strong}><Icon name={r.icon} /><span><b>{r.strong}</b> {r.text}</span></li>)}
          </ul>
        ) : <p className="wp-panel__reason">Too little was recorded to say.</p>}
      </Panel>
      <Panel id="gates" title={rows.length < 20 ? 'Gates' : 'Gates, last 20'} icon="bars" sub={gatesText(rows)} tight>
        <div className="wp-squares-wrap">
          <div className="wp-squares__labels ix-gate-labels" aria-hidden="true"><span>1,000 ft</span><span>500 ft</span></div>
          <ol className="wp-squares ix-gate-sq">
            {[...rows].reverse().map((r, i) => (
              <li className="wp-squares__item" data-now={i === rows.length - 1 ? '' : undefined} key={r.id}>
                <span className="wp-squares__sq" data-state={gateState(r.stable1000)} /><span className="wp-squares__sq" data-state={gateState(r.stable500)} />
                <span className="wp-visually-hidden">{`${dayText(r.date, view.today)}: ${gateSaid(r.stable1000)} at 1,000 ft, ${gateSaid(r.stable500)} at 500 ft`}</span>
              </li>
            ))}
          </ol>
        </div>
      </Panel>
    </div>
  );
}

export const approachMeasure = (view: Insights) => measure(view,
  'A point every quarter of a nautical mile from your own recordings, the distance measured back from the touchdown. Height is above the touchdown point, against a geometric 3 degree path, not the runway\'s own glide path. Flaps are the handle\'s position number. Settled is within 60 ft of the path.');

export function InsightsApproach({ view, approaches, onSub }: { view: Insights; approaches: () => Promise<ApproachesView>; onSub: (sub: Sub) => void }) {
  const [flown, setFlown] = useState<ApproachesView | null>(null);
  const [failed, setFailed] = useState<string | null>(null);
  const [asked, setAsked] = useState(0);
  const newest = view.logbook[0]?.id;
  useEffect(() => {
    let left = false;
    approaches().then((read) => { if (!left) { setFlown(read); setFailed(null); } }, (e: Error) => { if (!left) setFailed(e.message); });
    return () => { left = true; };
  }, [approaches, newest, asked]);

  const count = flown?.approaches.length ?? 0;
  const type = count ? oneType(flown!.approaches) : null;
  const sub = [type, 'from 10 nm to the runway',
    flown && count > 0 && flown.leftOut > 0 && `${plural(flown.leftOut, 'flight')} left out: no approach was recorded`].filter(Boolean).join(' · ');
  return (
    <>
      <div className="ix-crumb">
        <button type="button" className="wp-button wp-button--ghost wp-button--sm" onClick={() => onSub({ tab: 'home' })}><Icon name="chevron-left" />Insights</button>
        <h1 className="ix-title" tabIndex={-1}>{count > 1 ? `Your approach, last ${count}` : 'Your approach'}</h1>
        <p className="ix-title__sub">{sub}</p>
      </div>
      {failed && !flown ? (
        <Panel id="unread" title="Couldn't read your approaches." icon="needs-you" sub={failed}>
          <div><button type="button" className="wp-button wp-button--primary" onClick={() => { setFailed(null); setAsked((n) => n + 1); }}>Try again</button></div>
        </Panel>
      ) : !flown ? <Reading id="approaches" />
        : count === 0 ? (
          <section className="wp-panel" aria-label="Your approaches">
            <p className="wp-panel__reason">{`Your approaches show here after your first landing.${flown.leftOut ? ` ${plural(flown.leftOut, 'flight')} without a recorded approach.` : ''}`}</p>
          </section>
        ) : <div className="wp-page__row wp-page__row--wide wp-page__row--stretch"><Lanes view={view} flown={flown} /><Side view={view} flown={flown} /></div>}
    </>
  );
}

export const ApproachHow = ({ view }: { view: Insights }) => <HowMeasured id="approach-m" title="Your approach" measure={approachMeasure(view)} />;
