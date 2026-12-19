import { useEffect, useRef } from 'react';
import { networkFor, periodWords, readWords, startsWords, type AirlineEvent, type EventsView, type NetworkEvent } from '../events.ts';
import { frameFor, landPath, project } from '../worldMap.ts';
import { Icon } from './Icon.tsx';
import { CloseButton } from './Modal.tsx';
import { AirportName } from './AirportSuggest.tsx';

type Dot = 'focus' | 'event' | 'tour' | 'vatsim';

const kindWords: Record<NonNullable<AirlineEvent['kind']>, string> = { focus: 'Focus airport', event: 'Event', tour: 'Tour' };

/** The airline's events that are on, or not over yet. */
const current = (events: AirlineEvent[], now: string) => events.filter((e) => !e.end || Date.parse(e.end) >= Date.parse(now));

/** One airport the pilot can press: it filters the airline's flights to those to and from it. */
function AirportButton({ code, picked, onPick }: { code: string; picked: boolean; onPick: (code: string) => void }) {
  return (
    <button type="button" className="wp-event-airport" aria-pressed={picked} onClick={() => onPick(code)}>{code}<AirportName code={code} className="wp-event-airport__name" /></button>
  );
}

/**
 * The events panel of Fly: the airline's own events, then VATSIM's that count now, beside a small dark world map.
 * Focus airports, airline events and VATSIM events each have their own dot; connected airports and an event's routes
 * are thin lines. On a phone it is a sheet over the whole screen, the list first.
 */
export function EventsPanel({ view, airline, served, all, setAll, airport, pickAirport, onClose }: {
  view: EventsView; airline: string; served: Set<string>; all: boolean; setAll: (all: boolean) => void;
  airport: string | null; pickAirport: (code: string | null) => void; onClose: () => void;
}) {
  const title = useRef<HTMLHeadingElement>(null);
  useEffect(() => {
    title.current?.focus();
    const keys = (e: KeyboardEvent) => { if (e.key === 'Escape') onClose(); };
    document.addEventListener('keydown', keys);
    return () => document.removeEventListener('keydown', keys);
  }, []);
  const own = current(view.airline.events, view.now);
  const network = networkFor(view, served, all);
  const hidden = networkFor(view, served, true).length - networkFor(view, served, false).length;
  const pick = (code: string) => pickAirport(code === airport ? null : code);

  // The dots: one per airport, the airline's own over VATSIM's.
  const dots = new Map<string, Dot>();
  for (const e of network) for (const a of e.airports) dots.set(a, 'vatsim');
  for (const e of own) for (const a of e.airports) dots.set(a, e.kind ?? 'event');
  const lines: { from: string; to: string; kind: 'connected' | 'route' }[] = [
    ...own.flatMap((e) => e.airports.flatMap((a) => e.connected.map((c) => ({ from: a, to: c, kind: 'connected' as const })))),
    ...network.flatMap((e) => e.routes.map((r) => ({ ...r, kind: 'route' as const }))),
  ];
  const placed = (code: string) => (view.places[code] ? project(view.places[code][0], view.places[code][1]) : null);
  const ends = new Set(lines.flatMap((l) => [l.from, l.to]).filter((c) => !dots.has(c)));
  const frame = frameFor([...dots.keys(), ...ends].map(placed).filter((p): p is { x: number; y: number } => !!p));
  const unit = frame.w / 360;
  const unplaced = [...dots.keys()].filter((c) => !view.places[c]);
  const read = [view.airline.readAt && `${airline}: ${readWords(view.airline.readAt)}`, view.networkReadAt && `VATSIM: ${readWords(view.networkReadAt)}`]
    .filter(Boolean).join(' · ');

  const item = (key: string, dot: Dot, name: string, link: string | null, meta: string, airports: string[]) => (
    <li className="wp-event-item" key={key}>
      <span className="wp-event-dot" data-kind={dot} aria-hidden="true" />
      <div className="wp-event-item__main">
        {link ? <a className="wp-event-item__name" href={link} target="_blank" rel="noreferrer">{name}<Icon name="external" /></a>
          : <span className="wp-event-item__name">{name}</span>}
        <span className="wp-event-item__meta">{meta}</span>
        {airports.length > 0 && (
          <span className="wp-event-item__airports">
            {airports.map((a) => <AirportButton key={a} code={a} picked={airport === a} onPick={pick} />)}
          </span>
        )}
      </div>
    </li>
  );

  return (
    <>
      <div className="wp-dialog-backdrop" onClick={onClose} />
      <section className="wp-events" role="dialog" aria-modal="true" aria-labelledby="events-title" data-open="">
        <header className="wp-events__head">
          <div>
            <h2 className="wp-events__title" id="events-title" tabIndex={-1} ref={title}>Events</h2>
            {read && <p className="wp-events__read">{read}</p>}
          </div>
          <CloseButton label="Close the events" onClose={onClose} />
        </header>
        <div className="wp-events__body">
          <div className="wp-events__lists">
            <section className="wp-events__group" aria-labelledby="events-own">
              <h3 className="fx-cap" id="events-own">{airline} events</h3>
              {own.length > 0 ? (
                <ul className="wp-events__items">
                  {own.map((e) => item(`a${e.id}`, e.kind ?? 'event', e.name, e.link,
                    [e.kind ? kindWords[e.kind] : null, e.points !== null ? `+${e.points} points` : null, e.vatsimRequired ? 'VATSIM required' : null,
                      periodWords(e)].filter(Boolean).join(' · '),
                    [...e.airports, ...e.connected]))}
                </ul>
              ) : <p className="wp-events__none">{view.airline.at === 'reading' ? 'Reading your airline’s events.' : 'None that wayPoint could read.'}</p>}
            </section>
            <section className="wp-events__group" aria-labelledby="events-net">
              <div className="wp-events__group-head">
                <h3 className="fx-cap" id="events-net">VATSIM events now</h3>
                <button type="button" className="fx-chip" aria-pressed={all} onClick={() => setAll(!all)}>All events</button>
              </div>
              {network.length > 0 ? (
                <ul className="wp-events__items">
                  {network.map((e: NetworkEvent) => item(`n${e.id}`, 'vatsim', e.name, e.link,
                    [periodWords(e), startsWords(e, view.now)].filter(Boolean).join(' · '), e.airports))}
                </ul>
              ) : (
                <p className="wp-events__none">
                  {view.networkAt === 'noAnswer' ? 'VATSIM’s events can’t be read now.' : 'None at your airline’s airports, on now or within 2 hours.'}
                </p>
              )}
              {!all && hidden > 0 && <p className="wp-events__none">{hidden === 1 ? 'One more elsewhere.' : `${hidden} more elsewhere.`}</p>}
            </section>
          </div>
          <figure className="wp-events__map">
            <svg viewBox={`${frame.x} ${frame.y} ${frame.w} ${frame.h}`} role="img" aria-label="Where the events are" preserveAspectRatio="xMidYMid slice">
              <rect className="wp-events__sea" x={frame.x} y={frame.y} width={frame.w} height={frame.h} />
              <path className="wp-map__land" d={landPath} />
              {lines.map((l, i) => {
                const [a, b] = [placed(l.from), placed(l.to)];
                return a && b ? <line key={i} className="wp-events__line" data-kind={l.kind} x1={a.x} y1={a.y} x2={b.x} y2={b.y} vectorEffect="non-scaling-stroke" /> : null;
              })}
              {[...ends].map((code) => {
                const p = placed(code);
                return p ? <circle key={`e${code}`} className="wp-events__end" cx={p.x} cy={p.y} r={2.4 * unit} /> : null;
              })}
              {[...dots].map(([code, kind]) => {
                const p = placed(code);
                if (!p) return null;
                return (
                  <g key={code} className="wp-events__spot" data-kind={kind} data-picked={airport === code ? '' : undefined}
                    role="button" tabIndex={0} aria-label={`${code}: show its flights`} onClick={() => pick(code)}
                    onKeyDown={(e) => { if (e.key === 'Enter' || e.key === ' ') pick(code); }}>
                    {kind === 'focus' || kind === 'tour'
                      ? <rect className="wp-event-mark" data-kind={kind} x={p.x - 4 * unit} y={p.y - 4 * unit} width={8 * unit} height={8 * unit}
                        transform={kind === 'focus' ? `rotate(45 ${p.x} ${p.y})` : undefined} />
                      : <circle className="wp-event-mark" data-kind={kind} cx={p.x} cy={p.y} r={(kind === 'vatsim' ? 4.4 : 4.8) * unit} />}
                    <text className="wp-map__code" x={p.x} y={p.y - 8.5 * unit} textAnchor="middle" fontSize={7.5 * unit}>{code}</text>
                  </g>
                );
              })}
            </svg>
            <figcaption>
              <ul className="wp-legend">
                <li className="wp-legend__item"><span className="wp-event-dot" data-kind="focus" />Focus airport</li>
                <li className="wp-legend__item"><span className="wp-event-dot" data-kind="event" />{airline} event</li>
                <li className="wp-legend__item"><span className="wp-event-dot" data-kind="tour" />Tour</li>
                <li className="wp-legend__item"><span className="wp-event-dot" data-kind="vatsim" />VATSIM event</li>
              </ul>
              {unplaced.length > 0 && <p className="wp-events__none">Not on the map: {unplaced.join(', ')}.</p>}
            </figcaption>
          </figure>
        </div>
      </section>
    </>
  );
}
