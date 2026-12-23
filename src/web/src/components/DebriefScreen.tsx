import { Fragment, useEffect, useRef, useState } from 'react';
import { debriefText, type DebriefText } from '../debrief.ts';
import { MUTE_LABELS } from '../insights.ts';
import { firstFlight, noteText, scorePanel, touchdownSay } from '../score.ts';
import type { CoreError, PlanPost } from '../answer.ts';
import type { Brief, Debrief, MuteTopic, Snapshot } from '../state.ts';
import { PopupsContext, usePopups } from '../usePopups.ts';
import { usePageBanners } from '../useClosing.ts';
import { formatNumber, formatTime, isOnline, networkOf, scenarioName, type BannerText } from '../viewModel.ts';
import { ApproachPanel } from './ApproachPanel.tsx';
import { BarFrame } from './ActionBar.tsx';
import { BriefLines } from './BriefBox.tsx';
import { Banner } from './Banner.tsx';
import { CoachNote } from './CoachNote.tsx';
import { FirstFlight } from './FirstFlight.tsx';
import { NetworkBadge } from './Header.tsx';
import { Icon } from './Icon.tsx';
import { RealFlightPanel } from './RealFlightPanel.tsx';
import { HowMeasured } from './Measure.tsx';
import { LockButton } from './LockButton.tsx';
import { NavRail } from './NavRail.tsx';
import { bandOf } from './Logbook.tsx';
import { VitalBox } from './VitalBox.tsx';
import { ProfileChart, type ProbeState } from './ProfileChart.tsx';
import { ScorePanel } from './ScorePanel.tsx';
import { Toast, type ToastText } from './Toast.tsx';

/**
 * The answer first (design review 18): the landing rate with its band, where it touched down and whether it was stable at
 * 500 ft, then the one thing to try. What can't be told says so.
 */
export function Answer({ debrief }: { debrief: Debrief }) {
  const rate = debrief.metrics['landing.rate']?.value ?? null;
  const mark = rate !== null && debrief.band ? bandOf(rate, debrief.band) : null;
  const point = debrief.metrics['landing.point'];
  const gate = debrief.gates.find((g) => g.feet === 500);
  const note = debrief.notes.find((n) => n.kind === 'try') ?? debrief.notes[0];
  const told = note ? noteText(note) : null;
  // Every value has one shape, told or not: a figure, or the icon and why there is none.
  const unread = debrief.figures.readable ? 'Not recorded' : 'Not known';
  const figure = (text: string | null, none = unread) => (
    <span className="wp-answer__value" data-state={text === null ? 'unknown' : undefined}>{text ?? <><Icon name="unknown" />{none}</>}</span>
  );
  return (
    <div className="wp-answer">
      <dl className="wp-answer__band" aria-label="The landing at a glance">
        <div className="wp-answer__item">
          <dt>Landing rate</dt>
          <dd>{figure(rate === null ? null : formatNumber(rate))}{rate !== null && ' ft/min'}
            {mark && <span className="wp-band-mark" data-band={mark.kind}>{mark.words}</span>}</dd>
        </div>
        <div className="wp-answer__item">
          <dt>Touchdown</dt>
          <dd>{figure(point?.value == null ? null : formatNumber(Math.round(point.value)))}{point?.value != null && ` ${point.unit ?? 'm'} past the threshold`}</dd>
        </div>
        <div className="wp-answer__item">
          <dt>Stable at 500 ft</dt>
          <dd>{figure(gate?.stable == null ? null : gate.stable ? 'Yes' : 'No', 'Not judged')}</dd>
        </div>
      </dl>
      {told && <p className="wp-answer__coach"><Icon name={told.icon} /><span><b>{told.kicker}.</b> {told.line}</span></p>}
    </div>
  );
}

/** The flight in words. The landing stands above with its band, so its line is left out; as figures only what stands nowhere else on this page. */
function Summary({ summary, figures }: { summary: Brief; figures: boolean }) {
  const lines = summary.lines.filter((l) => (figures ? l.id === 'turbulence' || l.id === 'storms' : l.id !== 'landing'));
  return lines.length > 0 && (
    <div className="ol-brief">
      <ul aria-label="Flight summary"><BriefLines lines={lines} /></ul>
      {summary.foot && <p className="ol-brief__foot">{summary.foot}</p>}
    </div>
  );
}

function Times({ times }: { times: DebriefText['times'] }) {
  return (
    <ol className="wp-times">
      {times.stops.map((stop, i) => (
        <Fragment key={stop.name}>
          <li className="wp-times__stop">
            <span className="wp-times__name"><Icon name={stop.icon} />{stop.name}</span>
            {stop.plan && <span className="wp-times__plan"><span>plan</span> {stop.plan}</span>}
            <span className="wp-times__actual">{stop.at}</span>
            {stop.delta && <span className="wp-times__delta">{stop.delta}</span>}
          </li>
          {times.legs[i] && (
            <li className="wp-times__leg">
              <span className="wp-times__dur">{times.legs[i].duration}</span>
              <span className="wp-times__rule" />
              <span className="wp-times__what">{times.legs[i].what}</span>
            </li>
          )}
        </Fragment>
      ))}
    </ol>
  );
}

/** The two scores and the notes, above what was measured. */
function Verdict({ debrief, onMute }: { debrief: Debrief; onMute: Mute }) {
  const first = firstFlight(debrief);
  const panel = (id: string, score: Debrief['landing']) => score && <ScorePanel id={id} panel={scorePanel(debrief, score)} />;
  const notes = debrief.notes.map((note) => <CoachNote kind={note.kind} note={noteText(note)} topic={note.topic} onMute={onMute} key={note.kind} />);
  if (first) {
    return (
      <>
        <FirstFlight sub={first.sub} lines={first.lines} />
        {notes.length > 0 ? (
          <div className="wp-page__row wp-page__row--stretch">
            {panel('landing', debrief.landing)}
            <div className="wp-page__stack">{notes}</div>
          </div>
        ) : panel('landing', debrief.landing)}
        {panel('flight', debrief.flight)}
      </>
    );
  }
  return (
    <>
      <div className="wp-page__row wp-page__row--stretch">{panel('landing', debrief.landing)}{panel('flight', debrief.flight)}</div>
      {notes.length > 1 ? <div className="wp-page__row wp-page__row--stretch">{notes}</div> : notes}
    </>
  );
}

type Mute = (topic: MuteTopic, forGood: boolean) => void;

function Panels({ debrief, text, probe, onProbe, onMute, onCompare, comparing }: {
  debrief: Debrief; text: DebriefText; probe: ProbeState | null; onProbe: (probe: ProbeState | null) => void; onMute: Mute;
  onCompare: () => void; comparing: boolean;
}) {
  const [rate, ...rest] = text.touchdown.vitals;
  const say = touchdownSay(debrief);
  return (
    <>
      <Verdict debrief={debrief} onMute={onMute} />
      <section className="wp-panel" aria-labelledby="touchdown-title">
        <header className="wp-panel__head">
          <div>
            <h2 className="wp-panel__title" id="touchdown-title"><Icon name="landing" />Touchdown</h2>
            <p className="wp-panel__sub">{text.touchdown.sub}</p>
          </div>
          <div className="wp-panel__tools"><HowMeasured id="measure-touchdown" title="Touchdown" measure={text.touchdown.measure} /></div>
        </header>
        <div className="wp-touchdown wp-touchdown--stack">
          <div className="wp-touchdown__lead">
            <VitalBox vital={rate} lead />
            {say && <p className="wp-touchdown__say"><b>{say.strong}</b>{say.rest}</p>}
          </div>
          <div className="wp-stats wp-stats--sm">
            {rest.map((vital, i) => <VitalBox vital={vital} alignEnd={i === rest.length - 1} key={vital.key} />)}
          </div>
        </div>
      </section>
      <ApproachPanel debrief={debrief} />
      <section className="wp-panel" aria-labelledby="profile-title">
        <header className="wp-panel__head">
          <div>
            <h2 className="wp-panel__title" id="profile-title"><Icon name="stage-cruise" />The flight</h2>
            <p className="wp-panel__sub">The profile strip, continued. The flown line is solid.</p>
          </div>
          <div className="wp-panel__tools"><HowMeasured id="measure-profile" title="Profile" measure={text.profile.measure} /></div>
        </header>
        <ProfileChart figures={debrief.figures} profile={debrief.profile} end={debrief.endedAt ?? debrief.startedAt}
          start={debrief.start}
          probe={probe} onProbe={onProbe} topOfClimbAt={debrief.topOfClimbAt} topOfDescentAt={debrief.topOfDescentAt}
          plan={debrief.plan && debrief.start?.to ? { ...debrief.plan, from: debrief.start.from, to: debrief.start.to } : null} />
        <dl className={debrief.plan ? 'wp-facts wp-facts--4' : 'wp-facts'} aria-label={debrief.plan ? 'Plan against flown' : 'Tops'}>
          {text.profile.facts.map((fact) => (
            <div key={fact.name}>
              <dt>{fact.name}</dt>
              <dd data-state={fact.at ? undefined : 'unknown'}>
                {fact.at ?? <><Icon name="unknown" />{debrief.figures.readable ? 'Not recorded' : 'Not known'}</>}{fact.small && <small>{fact.small}</small>}
              </dd>
            </div>
          ))}
        </dl>
      </section>
      {debrief.real && <RealFlightPanel real={debrief.real} busy={comparing} onCompare={onCompare} />}
      <div className="wp-page__row wp-page__row--wide">
        <section className="wp-panel" data-state="unknown" aria-labelledby="fuel-title">
          <header className="wp-panel__head">
            <div>
              <h2 className="wp-panel__title" id="fuel-title"><Icon name="fuel" />Fuel by phase</h2>
            </div>
            <div className="wp-panel__tools">
              <HowMeasured id="measure-fuel" title="Fuel" measure={text.fuel.measure} />
            </div>
          </header>
          <p className="wp-panel__reason"><Icon name="unknown" /><span><b>{text.fuel.reason}</b></span></p>
          {text.fuel.planned.length > 0 && (
            <dl className="wp-facts wp-facts--3">
              {text.fuel.planned.map((fact) => (
                <div key={fact.name}>
                  <dt>{fact.name}</dt>
                  <dd className="wp-plan-value">{fact.value === null ? 'Not on the plan' : <><span className="wp-vital__flag">plan</span>{fact.value}</>}</dd>
                </div>
              ))}
            </dl>
          )}
        </section>
        {text.evening && (
          <section className="wp-panel" aria-labelledby="evening-title">
            <header className="wp-panel__head">
              <div>
                <h2 className="wp-panel__title" id="evening-title"><Icon name="timer" />Your evening</h2>
              </div>
              <div className="wp-panel__tools"><HowMeasured id="measure-evening" title="Your evening" measure={text.evening.measure} /></div>
            </header>
            <div className="wp-goal"><p className="wp-goal__progress">{text.evening.line}</p></div>
          </section>
        )}
      </div>
    </>
  );
}

export function DebriefScreen({ id, snapshot, lost, load, done, plan, onClose, flyOn, onNext, book = false, mute, compare }: {
  id: string; snapshot: Snapshot; lost: boolean; load: (flightId: string) => Promise<Debrief>;
  done: (flightId: string, without?: boolean) => Promise<void>; plan: (flightId: string, what: PlanPost) => Promise<void>; onClose: () => void;
  /** "Fly on from here", and what follows once it is answered. */
  flyOn?: (flightId: string, disconnect: boolean) => Promise<void>; onNext?: () => void;
  /** Opened from the Logbook: the rail stays there. */
  book?: boolean;
  mute: (topic: MuteTopic, forGood: boolean) => Promise<unknown>;
  /** Fetches the real flight's track, once: the press the panel's button makes. The debrief is read again after it. */
  compare?: (flightId: string) => Promise<unknown>;
}) {
  const app = useRef<HTMLDivElement>(null);
  const [read, setRead] = useState<{ id: string; debrief: Debrief | null; error: string | null } | null>(null);
  const [refusal, setRefusal] = useState<string | null>(null);
  const [again, setAgain] = useState(0);
  const [toast, setToast] = useState<ToastText | null>(null);
  const muting = useRef(false);
  const muteIt = async (topic: MuteTopic, forGood: boolean) => {
    if (muting.current) return;
    muting.current = true;
    setRefusal(null);
    try {
      await mute(topic, forGood);
      setToast({ icon: 'mute', title: `${MUTE_LABELS[topic]} muted`, body: forGood ? 'For good. Turn them on again under Insights.' : 'For 30 days. Turn them on again under Insights.' });
      setAgain((n) => n + 1);
    } catch (e) {
      setRefusal((e as Error).message);
    } finally {
      muting.current = false;
    }
  };
  const [comparing, setComparing] = useState(false);
  const comparingNow = useRef(false);
  const compareIt = async () => {
    if (comparingNow.current || !compare) return;
    comparingNow.current = true;
    setComparing(true);
    setRefusal(null);
    try {
      await compare(id);
      setAgain((n) => n + 1);
    } catch (e) {
      setRefusal((e as Error).message);
    } finally {
      comparingNow.current = false;
      setComparing(false);
    }
  };
  const [probe, setProbe] = useState<ProbeState | null>(null);
  const { popups } = usePopups(app, false, false, { pinned: !!probe?.pinned, hide: () => setProbe(null) });

  useEffect(() => {
    let left = false;
    load(id).then(
      (debrief) => { if (!left) setRead({ id, debrief, error: null }); },
      // The debrief on the page stays when it can't be read again.
      (e: Error) => { if (!left) setRead((now) => ({ id, debrief: now?.id === id ? now.debrief : null, error: e.message })); },
    );
    return () => { left = true; };
  }, [id, load, again]);

  const own = read?.id === id ? read : null;
  const debrief = own?.debrief ?? null;
  const text = debrief ? debriefText(debrief) : null;

  // Only the session's own completed flight is held open by the core; one from the list is just left.
  const flight = snapshot.flight?.status === 'completed' && snapshot.flight.id === id && !snapshot.flight.closed ? snapshot.flight : null;
  const next = book ? null : flight;
  const unsent = next?.asks?.some((a) => a.id === 'completePegasus' && (a.state === 'current' || a.state === 'waiting')) ?? false;
  // The press disconnects only when the line on the page says so.
  const leaves = next?.disconnectsOnNext ? debrief?.plan?.callsign ?? null : null;
  // The second press of either button would be refused after one that worked.
  const leaving = useRef(false);
  // Done with the report not seen as sent asks first; after a restart the question is there at once. "Send it" puts it
  // away for as long as wayPoint can send the report.
  const report = flight?.report;
  const [asked, setAsked] = useState(false);
  const [sent, setSent] = useState(false);
  const sending = !!report?.canSend && sent;
  const asking = !!report && !sending && (asked || report.afterRestart);
  const question = useRef<HTMLSpanElement>(null);
  useEffect(() => { if (asking && asked) question.current?.focus(); }, [asking, asked]);
  const ask = () => { setSent(false); setAsked(true); };
  const inPegasus = async (what: PlanPost) => {
    if (leaving.current) return;
    leaving.current = true;
    setRefusal(null);
    try {
      await plan(id, what);
      if (what.type === 'reportSend') setSent(true);
    } catch (e) {
      setRefusal((e as Error).message);
    } finally {
      leaving.current = false;
    }
  };
  const finish = async (on: boolean, without = false) => {
    if (!on && report && !without) { ask(); return; }
    if (leaving.current) return;
    leaving.current = true;
    setRefusal(null);
    try {
      if (on) await flyOn!(id, leaves !== null);
      else if (flight) await done(id, without);
    } catch (e) {
      // The report came to be asked for just now: the state that follows shows the question.
      if ((e as CoreError).code === 'report-open') ask();
      else setRefusal((e as Error).message);
      return;
    } finally {
      leaving.current = false;
    }
    (on ? onNext! : onClose)();
  };

  const failed = refusal ?? own?.error ?? null;
  const told: BannerText[] = failed ? [{ tone: 'needs-you', icon: 'needs-you', title: failed, body: '' }] : [];
  const lines = usePageBanners(told, snapshot, lost);
  const meta = [debrief ? (debrief.start ? scenarioName(debrief.start.scenario) : 'Recorded by itself') : null, debrief?.aircraft].filter(Boolean).join(' · ');
  return (
    <PopupsContext.Provider value={popups}>
      <div className="wp-app" ref={app}>
        <NavRail snapshot={snapshot} page={book ? 'logbook' : 'debrief'} />
        <header className="wp-app__header wp-flight-header">
          <div className="wp-flight-header__id">
            {debrief?.plan?.callsign && <span className="wp-flight-header__callsign">{debrief.plan.callsign}</span>}
            {meta && <span className="wp-flight-header__meta">{meta}</span>}
            {/* Only the flight the snapshot holds says anything of the network. */}
            <NetworkBadge network={snapshot.flight?.id === id && snapshot.flight.network ? snapshot.flight.network.state
              : isOnline(debrief?.start?.scenario) ? 'unknown' : 'offline'} scenario={debrief?.start?.scenario} />
          </div>
          <div className="wp-flight-header__end">
            <LockButton />
            <div className="wp-clock"><time className="wp-clock__utc" dateTime={snapshot.now}>{formatTime(snapshot.now)}</time></div>
          </div>
        </header>
        <BarFrame>
          <p className="wp-action-bar__next">
            {(debrief || asking) && (
              <>
                {(asking || (unsent && !sending)) && <span className="wp-action-bar__icon"><Icon name="needs-you" /></span>}
                <span className="wp-action-bar__text" ref={question} tabIndex={-1}>
                  {asking ? report.mayBeSent ? 'Your report may already be sent. Look in Pegasus before you press anything.'
                    : `The Pegasus report${debrief?.plan?.callsign ? ` for ${debrief.plan.callsign}` : ''} is not sent yet.`
                    : sending ? 'wayPoint is sending the report in Pegasus. Press Done once it is sent.'
                    : unsent ? 'The report was not seen as sent. Send it in Pegasus first.' : 'The flight is saved.'}
                  {leaves && !asking && ` Fly on from here also disconnects ${leaves} from ${networkOf(debrief?.start?.scenario)}.`}
                </span>
              </>
            )}
          </p>
          <div className="wp-action-bar__actions">
            {asking && (
              <>
                <button type="button" className="wp-button wp-button--ghost wp-button--lg" onClick={() => void finish(false, true)}>Finish without it</button>
                <button type="button" className="wp-button wp-button--primary wp-button--lg"
                  onClick={() => void inPegasus({ type: report.canSend ? 'reportSend' : 'pegasusOpen' })}>{report.canSend ? 'Send it' : 'Open Pegasus'}</button>
              </>
            )}
            {!asking && next && <button type="button" className="wp-button wp-button--ghost wp-button--lg" onClick={() => void finish(true)}>Fly on from here</button>}
            {!asking && <button type="button" className="wp-button wp-button--primary wp-button--lg" onClick={() => void finish(false)}>Done</button>}
          </div>
        </BarFrame>
        <Banner banners={lines} />
        <main className="wp-app__main">
          <div className="wp-app__content wp-page">
            <section className="wp-panel wp-debrief-head" aria-labelledby="debrief-title">
              <header className="wp-panel__head">
                <div>
                  <h1 className="wp-page__title" id="debrief-title" tabIndex={-1}>Debrief</h1>
                  {text && <p className="wp-panel__sub">{text.sub}</p>}
                </div>
                {text && <div className="wp-panel__tools"><HowMeasured id="measure-times" title="Times" measure={text.times.measure} /></div>}
              </header>
              {debrief && <Answer debrief={debrief} />}
              {debrief?.summary && <Summary summary={debrief.summary} figures={!!snapshot?.setup.briefFigures} />}
              {text && <Times times={text.times} />}
            </section>
            {debrief && text && <Panels debrief={debrief} text={text} probe={probe} onProbe={setProbe} onMute={(topic, forGood) => void muteIt(topic, forGood)}
              onCompare={() => void compareIt()} comparing={comparing} />}
          </div>
        </main>
        <Toast toast={toast} onDismiss={() => setToast(null)} />
      </div>
    </PopupsContext.Provider>
  );
}
