// Insights and the Logbook: one view read from the core, and the page the pilot is on.
import { useEffect, useRef, useState } from 'react';
import type { ApproachesView, GoalChoice, Coaching, Insights, MuteTopic, Snapshot } from '../state.ts';
import { InsightsAircraft, InsightsType } from './InsightsAircraft.tsx';
import { InsightsAirport, InsightsAirports } from './InsightsAirports.tsx';
import { ApproachHow, InsightsApproach } from './InsightsApproach.tsx';
import { InsightsEvenings } from './InsightsEvenings.tsx';
import type { CoachingCalls } from './FocusPanel.tsx';
import { homeMeasure, InsightsHome } from './InsightsHome.tsx';
import { InsightsShell, type Sub } from './InsightsShell.tsx';
import { InsightsYou } from './InsightsYou.tsx';
import { Logbook } from './Logbook.tsx';
import { ImportedPanel, ImportedRows, SeedCard } from './HistoryPanel.tsx';
import { Dialog } from './Modal.tsx';
import { Icon } from './Icon.tsx';
import { Panel } from './InsightsShell.tsx';
import { Reading } from './Reading.tsx';
import { useHistory, type History, type HistoryCalls } from '../useHistory.ts';
import { hoursText, measure, plural } from '../insights.ts';
import { HowMeasured } from './Measure.tsx';

export interface InsightsCalls {
  insights: () => Promise<Insights>;
  approaches: () => Promise<ApproachesView>;
  saveGoals: (goals: GoalChoice[], version: string) => Promise<Coaching>;
  mute: (topic: MuteTopic, forGood: boolean) => Promise<Coaching>;
  unmute: (topic: MuteTopic) => Promise<Coaching>;
}

const StartOne = ({ onStart }: { onStart?: () => void }) => (onStart
  ? <button type="button" className="wp-button wp-button--primary" onClick={onStart}>No flights yet. Start one.</button>
  : null);

const Lead = () => <p className="wp-page__lead">Nothing here yet, and that is fine. Your first debrief will be full on day one.</p>;

function EmptyScores({ onStart, titled }: { onStart?: () => void; titled?: boolean }) {
  return (
    <section className="wp-panel" aria-label="Your scores">
      {titled && (
        <header className="wp-panel__head">
          <div><h2 className="wp-panel__title"><Icon name="insights" />Your scores</h2></div>
        </header>
      )}
      <figure className="wp-chart">
        <div className="wp-chart__plot">
          <svg className="wp-chart__svg" role="img" aria-label="No flights yet." width="100%" height="100%" focusable="false">
            <line className="wp-chart__axis" x1="6%" x2="96%" y1="84%" y2="84%" />
          </svg>
          <p className="wp-chart__empty">
            <b>{titled && <Icon name="insights" />}No flights yet</b>
            <span>Fly once and your landing, your approach and your flight against the plan show up here.</span>
          </p>
        </div>
      </figure>
      <StartOne onStart={onStart} />
    </section>
  );
}

/** Nothing has been flown: the one thing to do is to start. */
const NoFlights = ({ onStart }: { onStart?: () => void }) => <><Lead /><EmptyScores onStart={onStart} /></>;

const coming: [icon: string, name: string, when: string][] = [
  ['logbook', 'First flight in your logbook', 'After your first flight'], ['insights', 'Trends', 'After 5 flights'],
  ['target', 'Goals and your own range', 'After 20 flights'],
];

/** Home before the first flight and without an import (frame 12). */
function FirstHome({ history, onStart }: { history: History; onStart?: () => void }) {
  return (
    <>
      <Lead />
      <SeedCard history={history} />
      <div className="wp-page__row wp-page__row--wide">
        <EmptyScores onStart={onStart} titled />
        <Panel id="milestones" title="Milestones" icon="award">
          <ul className="wp-milestones wp-milestones--rows">
            {coming.map(([icon, name, when]) => (
              <li className="wp-milestone" data-state="next" key={name}>
                <span className="wp-icon-tile"><Icon name={icon} /></span>
                <span className="wp-milestone__text"><span className="wp-milestone__name">{name}</span><span className="wp-milestone__when">{when}</span></span>
              </li>
            ))}
          </ul>
        </Panel>
      </div>
    </>
  );
}

export function InsightsPages({ snapshot, lost, sub, onSub, onOpen, onStart, insights, approaches, saveGoals, mute, unmute, ...calls }: InsightsCalls & HistoryCalls & {
  snapshot: Snapshot; lost: boolean; sub: Sub; onSub: (sub: Sub) => void; onOpen: (flightId: string) => void;
  /** Goes to Fly. */
  onStart: () => void;
}) {
  const [view, setView] = useState<Insights | null>(null);
  const [failed, setFailed] = useState<string | null>(null);
  const [refusal, setRefusal] = useState<string | null>(null);
  const [asked, setAsked] = useState(0);
  const [retrying, setRetrying] = useState(false);
  const [busy, setBusy] = useState(false);
  const sending = useRef(false);
  const alive = useRef(true);
  useEffect(() => {
    alive.current = true;
    return () => { alive.current = false; };
  }, []);

  // A flight that completed while the page was open is the newest recent one.
  const newest = snapshot.recent?.[0]?.id;
  useEffect(() => {
    let left = false;
    insights().then(
      (read) => { if (!left) { setView(read); setFailed(null); setRetrying(false); } },
      (e: Error) => { if (!left) { setFailed(e.message); setRetrying(false); } },
    );
    return () => { left = true; };
  }, [insights, newest, asked]);

  const history = useHistory(calls, () => setAsked((n) => n + 1));
  const [removing, setRemoving] = useState(false);

  const send = (post: () => Promise<Coaching>) => {
    if (sending.current) return;
    sending.current = true;
    setBusy(true);
    setRefusal(null);
    post().then(
      (coaching) => { if (alive.current) setView((now) => now && { ...now, coaching }); },
      (e: Error & { code?: string }) => {
        if (!alive.current) return;
        setRefusal(e.message);
        if (e.code === 'coaching-changed') setAsked((n) => n + 1);
      },
    ).finally(() => {
      sending.current = false;
      if (alive.current) setBusy(false);
    });
  };
  const coachingCalls: CoachingCalls = {
    busy,
    save: (goals, version) => send(() => saveGoals(goals, version)),
    unmute: (topic) => send(() => unmute(topic)),
  };

  const type = view?.types.find((t) => t.key === sub.key);
  const airport = view?.airports.airports.find((a) => a.code === sub.key);
  // A type or an airport that is no longer there falls back to its list.
  const tab = sub.tab === 'type' && view && !type ? 'aircraft' : sub.tab === 'airport' && view && !airport ? 'airports' : sub.tab;
  const page = () => {
    if (!view && failed && !retrying) {
      return (
        <Panel id="unread" title="Couldn't read your flights." icon="needs-you" sub={failed}>
          <div><button type="button" className="wp-button wp-button--primary" onClick={() => { setRetrying(true); setAsked((n) => n + 1); }}>Try again</button></div>
        </Panel>
      );
    }
    if (!view) return (
      <>
        <Reading id="logbook" />
        {/* Rows the size of what is coming, with the slow shimmer of round 16. */}
        <section className="wp-panel" aria-hidden="true" data-skeleton>
          <div className="wp-logbook">
            {[0, 1, 2, 3].map((i) => (
              <div className="wp-logbook__row" key={i}>
                {[0, 1, 2, 3, 4, 5].map((j) => <span className="wp-skeleton wp-skeleton--text wp-skeleton--shimmer" key={j} />)}
                <span />
              </div>
            ))}
          </div>
        </section>
      </>
    );
    if (tab === 'approach') return <InsightsApproach view={view} approaches={approaches} onSub={onSub} />;
    const { imported } = view;
    const brought = imported && (
      <>
        <ImportedPanel view={imported} now={view.now} history={history} onRemove={() => setRemoving(true)} />
        <ImportedRows rows={imported.rows} today={view.today} />
      </>
    );
    if (view.flights === 0) {
      // An import fills what counts it; everything else still waits for a flight.
      if (!imported) return tab === 'home' ? <FirstHome history={history} onStart={onStart} /> : <NoFlights onStart={onStart} />;
      const start = <div><StartOne onStart={onStart} /></div>;
      if (tab === 'home') {
        return (
          <>
            <p className="wp-page__lead">
              {`${plural(Number(hoursText(imported.onlineMinutes).replace(/\D/g, '')), 'hour')} online before your first flight with wayPoint. Imported history fills the calendar and the airport list; landings start with your first flight.`}
            </p>
            {brought}
            {start}
          </>
        );
      }
      if (tab === 'you') return <><InsightsYou view={view} />{start}</>;
      if (tab === 'airports') return <><InsightsAirports view={view} onSub={onSub} />{start}</>;
      if (tab === 'airport') return <InsightsAirport view={view} airport={airport!} />;
      return <NoFlights onStart={onStart} />;
    }
    switch (tab) {
      case 'home': return (
        <>
          <InsightsHome view={view} onSub={onSub} onOpen={onOpen} calls={coachingCalls} />
          {brought || <SeedCard history={history} />}
        </>
      );
      case 'you': return <InsightsYou view={view} />;
      case 'aircraft': return <InsightsAircraft view={view} onSub={onSub} />;
      case 'type': return <InsightsType view={view} type={type!} />;
      case 'airports': return <InsightsAirports view={view} onSub={onSub} />;
      case 'airport': return <InsightsAirport view={view} airport={airport!} />;
      case 'evenings': return <InsightsEvenings view={view} />;
      default: return <Logbook view={view} onOpen={onOpen} />;
    }
  };
  const subtitle = tab === 'logbook' && view?.flights
    ? `${plural(view.flights, 'flight')}. Newest first; a row opens its debrief.` : undefined;
  return (
    <InsightsShell snapshot={snapshot} lost={lost} sub={{ tab, key: sub.key }} onSub={onSub}
      told={refusal ?? (view ? failed : null)} subtitle={subtitle}
      headTool={tab === 'logbook' && view?.flights ? () => (
        <HowMeasured id="logbook-m" title="Logbook"
          measure={measure(view, "One row per flight. Block is off blocks to on blocks. The landing rate and the score are wayPoint's own.")} />
      ) : tab === 'home' && view?.flights ? () => <HowMeasured id="home-m" title="Insights" measure={homeMeasure(view)} />
        : tab === 'approach' && view ? () => <ApproachHow view={view} /> : undefined}
      dialog={removing && view?.imported ? (
        <Dialog title="Remove the imported history">
          <div className="wp-dialog__body">
            <p>{`It takes out all ${plural(view.imported.sessions + view.imported.alsoRecorded, 'imported session')} and nothing else.`}</p>
          </div>
          <div className="wp-dialog__actions">
            <button type="button" className="wp-button" onClick={() => setRemoving(false)}>Keep it</button>
            <button type="button" className="wp-button wp-button--danger" onClick={() => { setRemoving(false); history.remove(); }}>Remove the imported history</button>
          </div>
        </Dialog>
      ) : undefined}>
      {page()}
    </InsightsShell>
  );
}
