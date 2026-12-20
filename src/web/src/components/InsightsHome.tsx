// The home page of Insights (design 18, frame 1): the last flight, the 20 before it, what got better, and what is next.
import { Fragment, type CSSProperties } from 'react';
import { dayName, dayText, measure, milestoneText, MUTE_LABELS, numberText, plural } from '../insights.ts';
import {
  answers, flownProfile, formLines, homeNotes, kicker, NO_RUNWAY, notMeasured, rhythm, ring, stamps, strip, STRIP, STRIP_PHONE, STRIP_TOP, weeks,
} from '../insightsHome.ts';
import type { Debrief, Insights, Score } from '../state.ts';
import { formatNumber } from '../viewModel.ts';
import { Focus, type CoachingCalls } from './FocusPanel.tsx';
import { Icon } from './Icon.tsx';
import { Panel, type Sub } from './InsightsShell.tsx';

const runway = NO_RUNWAY.charAt(0).toLowerCase() + NO_RUNWAY.slice(1);
/** One "How measured" for the whole home page. */
export const homeMeasure = (view: Insights) => measure(view,
  `The last flight is as its debrief has it. The form is your first 10 flights that have the value against the last 10, as medians; below 20 nothing is compared. A focus goal is judged on your last 5 flights that can be judged for it. Touchdown point, centreline and crosswind: ${runway}.`,
  { footer: true });

export function Milestones({ items, today, rows, next }: {
  items: Insights['you']['milestones']; today: string; rows?: boolean; next?: Insights['you']['next'];
}) {
  return (
    <ul className={rows ? 'wp-milestones wp-milestones--rows' : 'wp-milestones'}>
      {items.map((m, i) => {
        const text = milestoneText(m, today);
        return (
          <li className="wp-milestone" key={`${m.kind} ${m.date} ${i}`}>
            <span className={rows ? 'wp-icon-tile' : 'wp-icon-tile wp-icon-tile--lg'}><Icon name={text.icon} /></span>
            <span className="wp-milestone__text"><span className="wp-milestone__name">{text.name}</span><span className="wp-milestone__when">{text.when}</span></span>
          </li>
        );
      })}
      {next && (
        <li className="wp-milestone" data-state="next">
          <span className="wp-icon-tile wp-icon-tile--lg"><Icon name="timer" /></span>
          <span className="wp-milestone__text"><span className="wp-milestone__name">{`${next.hours} hours`}</span><span className="wp-milestone__when">{plural(next.toGo, 'hour')} to go</span></span>
        </li>
      )}
    </ul>
  );
}

const pc = (n: number) => `${+n.toFixed(1)}%`;

function Ring({ score }: { score: Score }) {
  const parts = ring(score);
  const number = score.state === 'scored' ? score.number : null;
  const said = parts.map((p) => ` ${p.name} ${formatNumber(p.points)} of ${p.max}.`).join('');
  const arc = (length: number, offset: number) => ({ r: 42, cx: 50, cy: 50, strokeDasharray: `${length.toFixed(1)} 264`, strokeDashoffset: (-offset).toFixed(1) });
  return (
    <div className="ix-ring" role="img" aria-label={`${number === null ? 'No landing score yet' : `Landing score ${number} of 100, from ${score.counted} of ${score.of} parts`}.${said}`}>
      <svg viewBox="0 0 100 100" aria-hidden="true" focusable="false">
        <g transform="rotate(-90 50 50)">
          {parts.length === 0 && <circle className="ix-ring__track" r="42" cx="50" cy="50" />}
          {parts.map((p) => (
            <Fragment key={p.name}>
              <circle className="ix-ring__track" {...arc(p.length, p.offset)} />
              {p.filled > 0 && <circle className="ix-ring__fill" data-lost={p.lost ? '' : undefined} {...arc(p.filled, p.offset)} />}
            </Fragment>
          ))}
        </g>
      </svg>
      {number === null ? <span className="ix-ring__none">No score yet</span> : <><span className="ix-ring__num">{number}</span><span className="ix-ring__of">landing</span></>}
    </div>
  );
}

function Parts({ debrief, score }: { debrief: Debrief; score: Score }) {
  const flight = debrief.flight?.state === 'scored' ? debrief.flight.number : null;
  return (
    <ul className="ix-parts">
      {ring(score).map((p) => <li data-lost={p.lost ? '' : undefined} key={p.name}><span>{p.name}</span><b>{formatNumber(p.points)}<i>/{p.max}</i></b></li>)}
      {notMeasured(score).map((p) => <li data-unknown="" title={p.full} key={p.name}><span>{p.name}</span><b>{p.why}</b></li>)}
      {flight !== null && <li className="ix-parts__flight"><span>Flight score</span><b>{flight}</b></li>}
    </ul>
  );
}

function FlightProfile({ debrief }: { debrief: Debrief }) {
  const profile = flownProfile(debrief);
  if (!profile) return null;
  return (
    <figure className="ix-profile" data-short={profile.keyInCorner ? '' : undefined} role="img" aria-label={profile.label}>
      <svg viewBox="0 0 100 100" preserveAspectRatio="none" aria-hidden="true" focusable="false">
        {profile.area.map((d) => <path className="ix-profile__area" d={d} key={d} />)}
        {profile.plan && <path className="ix-profile__plan" d={profile.plan} />}
        {profile.flown.map((d) => <path className="ix-profile__flown" d={d} key={d} />)}
      </svg>
      {profile.marks.map((m) => (
        <span className="ix-profile__mark" data-side={m.side} style={m.side === 'left' ? { right: pc(100 - m.at) } : { left: pc(m.at) }} key={m.name}>
          {m.name}{m.note && <b>{m.note}</b>}
        </span>
      ))}
      {profile.level && <span className="ix-profile__level">{profile.level}</span>}
      <span className="ix-profile__key" data-place={profile.keyInCorner ? 'corner' : undefined}><i />flown{profile.plan && <><i data-plan="" />plan</>}</span>
    </figure>
  );
}

const Skyline = () => (
  <svg className="wp-skyline" viewBox="0 0 400 120" preserveAspectRatio="xMaxYMax slice" aria-hidden="true" focusable="false"><use href="#sky-airfield" /></svg>
);
const Place = ({ code }: { code: string }) => <span className="wp-airport"><span className="wp-airport__code">{code}</span></span>;

/** The newest flight, as its debrief has it. */
function LastFlight({ view, onOpen }: { view: Insights; onOpen: (flightId: string) => void }) {
  const row = view.logbook[0];
  const debrief = view.home.latest;
  const notes = debrief ? homeNotes(debrief) : [];
  return (
    <section className="wp-panel ix-hero" aria-labelledby="last-title">
      <div className="ix-hero__art" aria-hidden="true"><Skyline /></div>
      <header className="ix-hero__head">
        <div>
          <p className="ix-kicker"><Icon name="stage-on-stand" />{kicker(row, debrief, view.today)}</p>
          <h2 className="ix-hero__route" id="last-title">
            <Place code={row.from ?? 'Not recorded'} />
            <span className="ix-hero__to"><Icon name="route-plane" /><span className="wp-visually-hidden">to</span></span>
            <Place code={row.to ?? (row.toReason === 'noAirport' ? 'No airport' : 'Not recorded')} />
          </h2>
        </div>
        <button type="button" className="wp-button wp-button--sm" onClick={() => onOpen(row.id)}>Open debrief<Icon name="chevron-right" /></button>
      </header>
      {!debrief ? <p className="wp-panel__reason">The recording of this flight can't be read.</p> : (
        <>
          <div className="ix-hero__body">
            {debrief.landing && <div className="ix-score"><Ring score={debrief.landing} /><Parts debrief={debrief} score={debrief.landing} /></div>}
            <div className="ix-hero__main">
              <dl className="ix-answers">
                {answers(debrief).map((a) => (
                  <div key={a.name}>
                    <dt>{a.name}</dt>
                    <dd>
                      {a.value === null ? <span className="ix-unit">{a.none}</span>
                        : <><span className={a.words ? 'ix-fig ix-fig--words' : 'ix-fig'}>{a.value}</span>{a.unit && <span className="ix-unit">{a.unit}</span>}</>}
                    </dd>
                    {a.flag && <dd className="ix-flag" data-tone={a.tone ?? undefined}><Icon name={a.tone === 'ok' ? 'check' : a.tone === 'try' ? 'target' : 'minus'} />{a.flag}</dd>}
                  </div>
                ))}
              </dl>
            </div>
          </div>
          <FlightProfile debrief={debrief} />
          {notes.length > 0 && (
            <ul className="ix-notes">
              {notes.map((n) => (
                <li data-kind={n.kind} key={n.kind}>
                  <Icon name={n.kind === 'good' ? 'star' : 'target'} /><span>{n.kind === 'good' ? <b>{n.text}</b> : <><b>To try.</b> {n.text}</>}</span>
                </li>
              ))}
            </ul>
          )}
        </>
      )}
    </section>
  );
}

function Form({ view }: { view: Insights }) {
  const lines = formLines(view);
  const compared = lines.some((l) => l.was !== null);
  const fuel = view.home.latest?.plan?.fuel.burnKg ?? null;
  return (
    <section className="wp-panel" aria-labelledby="form-title">
      <header className="wp-panel__head">
        <div>
          <h2 className="wp-panel__title" id="form-title"><Icon name="gauge" />Your form</h2>
          <p className="wp-panel__sub ix-keyline">
            {compared && <><span className="ix-key ix-key--then" />first 10 flights</>}
            <span className="ix-key ix-key--now" />{view.flights === 1 ? 'your flight' : `last ${Math.min(view.flights, 10)}`}
            <span className="ix-key ix-key--zone" />your aim
          </p>
        </div>
      </header>
      <ul className="ix-form">
        {lines.map((l) => (
          <li className="ix-form__row" data-unknown={l.tape ? undefined : ''} key={l.id}>
            <span className="wp-icon-tile wp-icon-tile--sm"><Icon name={l.icon} /></span>
            <span className="ix-form__text">
              <span className="ix-form__name">{l.name}</span>
              <span className="ix-form__say">{l.before} {l.value && <b>{l.value}</b>}{l.after && ` ${l.after}`}{l.was && `, was ${l.was}`}</span>
            </span>
            {l.tape ? (
              <span className="ix-tape" role="img" aria-label={l.label}>
                <span className="ix-tape__zone" style={{ left: pc(l.tape.zoneFrom), width: pc(l.tape.zoneTo - l.tape.zoneFrom) }} />
                {l.tape.then !== null && (
                  <>
                    <span className="ix-tape__link" style={{ left: pc(Math.min(l.tape.then, l.tape.now)), width: pc(Math.abs(l.tape.now - l.tape.then)) }} />
                    <span className="ix-tape__then" style={{ left: pc(l.tape.then) }} />
                  </>
                )}
                <span className="ix-tape__now" style={{ left: pc(l.tape.now) }} />
              </span>
            ) : <span className="ix-tape ix-tape--none" />}
            {l.word && <span className="ix-form__word" data-quiet={l.word.quiet ? '' : undefined}><Icon name={l.word.icon} />{l.word.text}</span>}
          </li>
        ))}
        {fuel !== null && (
          <li className="ix-form__row" data-unknown="">
            <span className="wp-icon-tile wp-icon-tile--sm"><Icon name="fuel" /></span>
            <span className="ix-form__text"><span className="ix-form__name">Fuel</span><span className="ix-form__say">Trip fuel, last flight</span></span>
            <span className="ix-tape ix-tape--none" />
            <span className="ix-form__word">{formatNumber(fuel)} kg <span className="wp-badge">plan</span></span>
          </li>
        )}
      </ul>
    </section>
  );
}

export const gateState = (ok: boolean | null) => (ok === true ? 'stable' : ok === null ? 'unknown' : undefined);
export const gateSaid = (ok: boolean | null) => (ok === true ? 'stable' : ok === null ? 'not recorded' : 'not yet stable');
/** The columns that carry their date; the phone shows the last ten only. */
const DATED = [0, 5, 10, 15, STRIP - 1];

function Strip({ view, onSub }: { view: Insights; onSub: (sub: Sub) => void }) {
  const { band, today } = view;
  const height = (rate: number) => pc(Math.min(100, (rate / STRIP_TOP) * 100));
  return (
    <section className="wp-panel" aria-labelledby="strip-title">
      <header className="wp-panel__head">
        <div>
          <h2 className="wp-panel__title" id="strip-title"><Icon name="bars" /><span className="ix-wide">Your last 20 flights</span><span className="ix-narrow">Your last 10 flights</span></h2>
          <p className="wp-panel__sub">{`Your band is ${band.from} to ${band.to} ft/min. Anywhere in it is a good landing.`}</p>
        </div>
        <div className="wp-panel__tools">
          <button type="button" className="wp-button wp-button--ghost wp-button--sm" onClick={() => onSub({ tab: 'approach' })}>Approach, in depth<Icon name="chevron-right" /></button>
        </div>
      </header>
      <div className="ix-strip">
        <div className="ix-strip__labels" aria-hidden="true">
          <span className="ix-strip__axis">{[STRIP_TOP, band.to, band.from].map((v) => <i style={{ bottom: height(v) }} key={v}>{v}</i>)}</span>
          <span>1,000 ft</span><span>500 ft</span><span>Score</span><span />
        </div>
        <ol className="ix-cols" aria-label="Landing rate, stable at 1,000 ft and 500 ft, and landing score of your last flights, oldest first.">
          <li className="ix-band" aria-hidden="true" style={{ '--band-from': band.from / STRIP_TOP, '--band-to': band.to / STRIP_TOP } as CSSProperties} />
          {strip(view.logbook).map((row, i) => {
            const name = i < STRIP - STRIP_PHONE ? 'ix-col ix-col--old' : 'ix-col';
            if (!row) return <li className={name} aria-hidden="true" key={i}><span className="ix-col__plot" /></li>;
            const now = i === STRIP - 1;
            const rate = row.rate === null ? null : Math.round(row.rate);
            const inside = rate !== null && rate >= band.from && rate <= band.to;
            const score = row.landing.state === 'scored' ? row.landing.number : null;
            const said = `${dayText(row.date, today)}: ${rate === null ? 'landing rate not recorded' : `${numberText(rate)} ft/min, ${inside ? 'in' : 'outside'} your band`}`;
            return (
              <li className={name} data-now={now ? '' : undefined} title={said} key={row.id}>
                <span className="ix-col__plot" aria-hidden="true">
                  {rate !== null && <span className="ix-dot" data-kind={now ? 'now' : inside ? 'in' : 'out'} style={{ bottom: height(rate) }} />}
                  {rate !== null && (now || !inside) && <span className={now ? 'ix-col__say' : 'ix-col__say ix-col__say--quiet'} style={{ bottom: height(rate) }}>{numberText(rate)}</span>}
                </span>
                <span className="wp-squares__sq" data-state={gateState(row.stable1000)} aria-hidden="true" />
                <span className="wp-squares__sq" data-state={gateState(row.stable500)} aria-hidden="true" />
                <span className="ix-col__score" aria-hidden="true">{score}</span>
                <span className="ix-col__date" aria-hidden="true">{DATED.includes(i) && dayText(row.date, row.date)}</span>
                <span className="wp-visually-hidden">{`${said}, ${gateSaid(row.stable1000)} at 1,000 ft, ${gateSaid(row.stable500)} at 500 ft, ${score === null ? 'no score' : `score ${score}`}`}</span>
              </li>
            );
          })}
        </ol>
      </div>
      <ul className="wp-legend">
        <li className="wp-legend__item"><span className="ix-dot ix-dot--key" data-kind="in" />In the band</li>
        <li className="wp-legend__item"><span className="ix-dot ix-dot--key" data-kind="out" />Outside it</li>
        <li className="wp-legend__item"><span className="ix-dot ix-dot--key" data-kind="now" />{dayName(view.logbook[0].date, today)}</li>
        <li className="wp-legend__item"><span className="wp-squares__sq ix-sq-key" data-state="stable" />Stable</li>
        <li className="wp-legend__item"><span className="wp-squares__sq ix-sq-key" />Not yet</li>
        <li className="wp-legend__item"><span className="wp-squares__sq ix-sq-key" data-state="unknown" />Not recorded</li>
      </ul>
    </section>
  );
}

function Next({ next }: { next: NonNullable<Insights['you']['next']> }) {
  const { landings, toGo } = next.streak;
  const rows = [
    { tint: 'teal', icon: 'landing', name: `${landings === 10 ? 'Ten' : landings} in a row in your band`, share: (landings - toGo) / landings, left: `${toGo} to go` },
    { tint: 'sand', icon: 'timer', name: `${formatNumber(next.hours)} hours`, share: (next.hours - next.toGo) / next.hours, left: `${formatNumber(next.toGo)} h to go` },
  ];
  return (
    <Panel id="next" title="Next up" icon="award" tight>
      <ul className="ix-next">
        {rows.map((r) => (
          <li key={r.name}>
            <span className="wp-icon-tile wp-icon-tile--sm" data-tint={r.tint}><Icon name={r.icon} /></span>
            <span className="ix-next__text"><b>{r.name}</b><span className="ix-bar" aria-hidden="true"><i style={{ width: pc(r.share * 100) }} /></span></span>
            <span className="ix-next__left">{r.left}</span>
          </li>
        ))}
      </ul>
    </Panel>
  );
}

function Passport({ view, onSub }: { view: Insights; onSub: (sub: Sub) => void }) {
  const been = view.airports.airports.filter((a) => a.visits > 0).length;
  const shown = stamps(view);
  return (
    <Panel id="passport" title="Your passport" icon="globe" tight
      sub={been ? `${plural(been, 'airport')}. Newest stamp first.` : 'Your first landing at an airport puts a stamp here.'}
      tools={<button type="button" className="wp-button wp-button--ghost wp-button--sm" onClick={() => onSub({ tab: 'airports' })}>All airports<Icon name="chevron-right" /></button>}>
      {shown.length > 0 && (
        <ul className="ix-stamps">
          {shown.map((s) => (
            <li className="ix-stamp" key={s.code}>
              <span className="ix-stamp__art" aria-hidden="true"><Skyline /></span><span className="ix-stamp__text"><b>{s.code}</b><i>{s.text}</i></span>
            </li>
          ))}
        </ul>
      )}
    </Panel>
  );
}

function Rhythm({ view }: { view: Insights }) {
  const counts = weeks(view);
  const most = Math.max(3, ...counts);
  return (
    <Panel id="rhythm" title="Your rhythm" icon="calendar" sub={rhythm(view)} tight>
      <ol className="ix-weeks" role="img" aria-label={`Flights a week over the last 10 weeks: ${counts.join(', ')}.`}>
        {counts.map((n, i) => (
          <li className="ix-week" data-now={i === counts.length - 1 ? '' : undefined} key={i}>
            <span className="ix-week__n">{n || ''}</span><span className="ix-week__bar" style={{ height: pc(n ? (n / most) * 85 : 4) }} data-none={n ? undefined : ''} />
          </li>
        ))}
      </ol>
    </Panel>
  );
}

function Muted({ view, calls }: { view: Insights; calls: CoachingCalls }) {
  return (
    <Panel id="muted" title="Muted notes" icon="mute" tight>
      <ul className="wp-caught">
        {view.coaching.muted.map((m) => (
          <li className="wp-caught__item" key={m.topic}>
            <span className="wp-caught__when">{m.until ? `Until ${dayText(m.until, view.today)}` : 'For good'}</span>
            <span className="wp-caught__what"><b>{MUTE_LABELS[m.topic]}</b></span>
            <span className="wp-insights__change">
              <button type="button" className="wp-button wp-button--sm" disabled={calls.busy} onClick={() => calls.unmute(m.topic)}>Turn on</button>
            </span>
          </li>
        ))}
      </ul>
    </Panel>
  );
}

const Row = ({ children }: { children: React.ReactNode }) => <div className="wp-page__row wp-page__row--wide wp-page__row--stretch">{children}</div>;

export function InsightsHome({ view, onSub, onOpen, calls }: {
  view: Insights; onSub: (sub: Sub) => void; onOpen: (flightId: string) => void; calls: CoachingCalls;
}) {
  return (
    <>
      <Row><LastFlight view={view} onOpen={onOpen} /><Form view={view} /></Row>
      <Row>
        <Strip view={view} onSub={onSub} />
        <div className="wp-page__stack">
          <Focus view={view} calls={calls} />
          {view.you.next && <Next next={view.you.next} />}
          {view.coaching.muted.length > 0 && <Muted view={view} calls={calls} />}
        </div>
      </Row>
      <Row><Passport view={view} onSub={onSub} /><Rhythm view={view} /></Row>
    </>
  );
}
