// The VATSIM history: the card that offers it, what a read shows, and what was brought in.
import { useContext, useState, type ReactNode } from 'react';
import { blockText, dayText, hoursText, monthWord, plural } from '../insights.ts';
import type { HistoryPreview, ImportedRow, ImportedView } from '../state.ts';
import type { History } from '../useHistory.ts';
import { formatTime } from '../viewModel.ts';
import { Dash } from './Dash.tsx';
import { Icon } from './Icon.tsx';
import { AirportCode } from './InsightsAirports.tsx';
import { HowMeasured } from './Measure.tsx';
import { PlacesContext } from './NavRail.tsx';
import { Reading } from './Reading.tsx';
import { Tip } from './Tip.tsx';
import { tips } from '../tips.ts';
import { withRole } from '../tools.ts';

const TITLE = 'Start with the flying you have already done';
const IN = 'Your VATSIM history is in';

const month = (date: string) => `${monthWord(date)} ${date.slice(0, 4)}`;

const Facts = ({ label, first, sessions, minutes, routes, since }: {
  label: string; first: string; sessions: number; minutes: number; routes: number; since: string | null;
}) => (
  <dl className="wp-facts wp-facts--4" aria-label={label}>
    <div><dt>{first}</dt><dd>{plural(sessions, 'session')}</dd></div>
    <div><dt>Hours online</dt><dd>{hoursText(minutes)} h</dd></div>
    <div><dt>Filings with a route</dt><dd>{routes} <small>the last 50</small></dd></div>
    <div><dt>Since</dt><dd>{since ? month(since) : "Not in VATSIM's history"}</dd></div>
  </dl>
);

/** What a preview says besides its facts: the last day, VATSIM's own total and what was left out. */
function previewLines(preview: HistoryPreview): string[] {
  if (preview.sessions === 0) return ['VATSIM publishes no past sessions for this ID.'];
  const total = preview.pilotHours === null ? "not in VATSIM's history" : `${Math.round(preview.pilotHours)} h`;
  const left = [
    preview.controllers > 0 && plural(preview.controllers, 'controller session'),
    preview.unfinished > 0 && `${preview.unfinished} not finished`,
    preview.unreadable > 0 && `${preview.unreadable} that can't be read`,
  ].filter(Boolean).join(', ');
  return [
    `${preview.last ? `Last session ${dayText(preview.last.slice(0, 10), preview.readAt.slice(0, 10))}. ` : ''}VATSIM's total for you: ${total}.`,
    left ? `Left out: ${left}.` : '',
    preview.new > 0 ? ''
      : preview.gainRoute > 0 ? `Nothing new, but ${plural(preview.gainRoute, 'session')} ${preview.gainRoute === 1 ? 'gets its' : 'get their'} route.`
        : 'Nothing new: all of it is already here.',
  ].filter(Boolean);
}

/** A read from its first press to the second: its words, its main button, and the preview's facts. */
function readSteps(history: History, button: (words: string, press: () => void) => ReactNode) {
  const now = history.state;
  const lines: ReactNode[] = [];
  const line = (text: string, props: object = {}) => lines.push(<p className="wp-seed__body" key={lines.length} {...props}>{text}</p>);
  let action: ReactNode = null, facts: ReactNode = null, leave: ReactNode = null;
  if (now?.state === 'reading') {
    const of = now.total === null ? plural(now.read ?? 0, 'session') : `${now.read ?? 0} of ${plural(now.total, 'session')}`;
    // The count goes on beside the sign, not in it: it is not read out at every step.
    lines.push(<div className="wp-seed__body wp-reading" key="reading">{!history.unanswered && <Reading id="history" />}<span>{of}</span></div>);
    action = button('Stop', history.drop);
  } else if (now?.state === 'preview' && now.preview) {
    const preview = now.preview;
    previewLines(preview).forEach((text) => line(text));
    if (preview.incomplete) {
      lines.push(<p className="wp-seed__body wp-icon-label" role="alert" key="incomplete"><Icon name="needs-you" />{preview.incomplete}</p>);
    }
    if (preview.new > 0 || preview.gainRoute > 0) action = button('Bring in my VATSIM history', () => history.bringIn(preview.stamp));
    leave = <button type="button" className="wp-button wp-button--ghost wp-button--sm" onClick={history.drop}>Not now</button>;
    if (preview.sessions > 0) {
      facts = <Facts label="Preview" first="Preview: what VATSIM has" sessions={preview.sessions} minutes={preview.onlineMinutes}
        routes={preview.withRoute} since={preview.first} />;
    }
  } else if (now?.state === 'failed') {
    line(now.problem ?? "wayPoint couldn't read your VATSIM history.");
    action = button('Try again', history.read);
  }
  if (history.problem) line(history.problem, { role: 'alert' });
  return { lines, action, facts, leave };
}

/** Before anything is brought in (frame 12; compact on the first run's last step, frame 01 f10). */
export function SeedCard({ history, compact }: { history: History; compact?: boolean }) {
  const places = useContext(PlacesContext);
  const now = history.state;
  if (!now) return null;
  const button = (words: string, press: () => void, icon = true) => {
    const inside = <>{icon && <Icon name="import" />}{words}</>;
    return compact
      ? <a className="wp-button" href="#" onClick={(e) => { e.preventDefault(); press(); }}>{inside}</a>
      : <button type="button" className="wp-button wp-button--primary wp-button--lg" onClick={press}>{inside}</button>;
  };
  const kept = compact && now.state === 'idle' ? now.kept : null;
  const steps = readSteps(history, (words, press) => button(words, press, words === 'Bring in my VATSIM history'));
  const body = compact ? 'VATSIM publishes your past sessions. wayPoint can bring them in for Insights, marked imported.'
    : 'VATSIM publishes your past sessions. wayPoint can bring them in for hours, airports and the calendar. They are marked imported and never used for landing or fuel notes.';
  let { action } = steps;
  if (!kept && !now.hasId) action = button('Settings', () => places('settings', { plugin: withRole('network') }), false);
  else if (!kept && now.state === 'idle') action = button('See what VATSIM has', history.read);
  return (
    <section className={compact ? 'wp-card wp-card--compact' : 'wp-panel'} aria-labelledby="history-seed">
      <div className="wp-seed">
        <div>
          <h2 className="wp-seed__title" id="history-seed">{kept ? IN : TITLE}{!compact && !kept && <Tip id="tip-import" about="bringing in VATSIM history">{tips.import}</Tip>}</h2>
          <p className="wp-seed__body">
            {kept ? `${plural(kept.sessions, 'session')}, ${hoursText(kept.onlineMinutes)} h online`
              : !now.hasId ? `${body} It needs your VATSIM ID.`
                : now.state === 'idle' ? `${body} Nothing is kept until you bring it in.` : body}
          </p>
          {steps.lines}
          {steps.leave}
          {compact && steps.facts}
        </div>
        {!kept && action}
        {!compact && steps.facts}
      </div>
    </section>
  );
}

const method = 'Past sessions as VATSIM publishes them, with routes from your last 50 filings. Hours are time connected, not block time. '
  + 'A session is a flight wayPoint recorded, and counts there once, when the two overlap by half of either and the callsign or the route agrees, or nothing differs. '
  + 'Unclear is not matched. A long session that matches one short flight is left out whole. Airports come from the filing.';

/** What was brought in (frame 13), with a way to read it again and to remove it. */
export function ImportedPanel({ view, now, history, onRemove }: { view: ImportedView; now: string; history: History; onRemove: () => void }) {
  const time = formatTime(view.broughtInAt);
  const date = view.broughtInAt.slice(0, 10);
  const at = date === now.slice(0, 10) ? `at ${time}` : `on ${dayText(date, now.slice(0, 10))} at ${time}`;
  const steps = readSteps(history, (words, press) => <button type="button" className="wp-button wp-button--sm" onClick={press}>{words}</button>);
  const reading = history.state?.state === 'reading' || history.state?.state === 'preview' || history.state?.state === 'failed';
  return (
    <section className="wp-panel" aria-labelledby="history-in">
      <div className="wp-seed">
        <div>
          <h2 className="wp-seed__title" id="history-in">{IN}</h2>
          <p className="wp-seed__body">{`Brought in ${at}. It counts for hours, airports and the calendar, and is marked imported everywhere. It is never used for landing or fuel notes.`}</p>
          {view.alsoRecorded > 0 && (
            <p className="wp-seed__body">
              {view.alsoRecorded === 1 ? '1 more is a flight wayPoint recorded; it counts there, once.'
                : `${view.alsoRecorded} more are flights wayPoint recorded; they count there, once.`}
            </p>
          )}
          {view.noRoute > 0 && (
            <p className="wp-seed__body">
              {`${plural(view.noRoute, 'session')} ${view.noRoute === 1 ? 'has' : 'have'} no filing, so no route. ${view.noRoute === 1 ? 'It counts' : 'They count'} for hours and days, not for airports.`}
            </p>
          )}
        </div>
        <HowMeasured id="imported-m" title="Imported history" measure={{
          source: "VATSIM's public history for the VATSIM ID in your VATSIM connection", age: `Brought in ${at}`,
          method: `${method} Method ${view.method}.`, stale: false,
          footer: 'Imported history has routes, dates and hours only. It is never used for landing or fuel notes.',
        }} />
        <Facts label="Imported" first="Imported" sessions={view.sessions} minutes={view.onlineMinutes} routes={view.withRoute} since={view.since} />
        <div>
          {steps.lines}
          {steps.facts}
          <p className="wp-seed__body">
            {reading ? <>{steps.action} {steps.leave}</> : (
              <button type="button" className="wp-button wp-button--sm" onClick={history.read}><Icon name="import" />Bring in again</button>
            )}
            {' '}
            <button type="button" className="wp-button wp-button--ghost wp-button--sm" onClick={onRemove}>Remove the imported history</button>
          </p>
        </div>
      </div>
    </section>
  );
}

const PAGE = 50;
const NOT_IN_HISTORY = "not in VATSIM's history";

const Filed = ({ code }: { code: string | null }) => (code === null ? <AirportCode code={null} why={NOT_IN_HISTORY} /> : (
  <span className="wp-airport wp-airport--sm"><span className="wp-airport__code">{code}</span><span className="wp-airport__name">filed</span></span>
));

/** One row per imported session, newest first: nothing in it opens, and nothing about its landing is known. */
export function ImportedRows({ rows, today }: { rows: ImportedRow[]; today: string }) {
  const [shown, setShown] = useState(PAGE);
  return (
    <section className="wp-panel" aria-label="Flights, imported">
      <div className="wp-logbook">
        <div className="wp-logbook__head" aria-hidden="true">
          <span>Date</span><span>Route</span><span>Aircraft</span><span className="wp-logbook__num">Block time</span>
          <span className="wp-logbook__num">Landing</span><span className="wp-logbook__num">Score</span><span />
        </div>
        {rows.slice(0, shown).map((row, i) => (
          <div className="wp-logbook__row" data-state="imported" key={i}>
            <span className="wp-logbook__date">{dayText(row.date, today)}</span>
            {row.from === null && row.to === null ? <span>No route: no filing</span> : (
              <span className="wp-route" role="group" aria-label={`${row.from ?? NOT_IN_HISTORY} to ${row.to ?? NOT_IN_HISTORY}, filed`}>
                <Filed code={row.from} />
                <span className="wp-route__leg"><span className="wp-visually-hidden">to</span><Icon name="route-plane" /></span>
                <Filed code={row.to} />
              </span>
            )}
            <span className="wp-logbook__ac"><span className="wp-imported"><Icon name="import" />Imported from VATSIM</span></span>
            <span className="wp-logbook__num">{blockText(row.onlineMinutes)}<small>online</small></span>
            <span className="wp-logbook__num" data-state="unknown"><Dash why={NOT_IN_HISTORY} /></span>
            <span className="wp-logbook__num" data-state="unknown" />
            <span />
          </div>
        ))}
      </div>
      {rows.length > shown && <button type="button" className="wp-button" onClick={() => setShown(shown + PAGE)}>Show more</button>}
    </section>
  );
}
