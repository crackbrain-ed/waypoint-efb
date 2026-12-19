import { useContext } from 'react';
import type { RecentFlight } from '../state.ts';
import { kindNames, shortDate, switchesOf } from '../viewModel.ts';
import { Icon } from './Icon.tsx';
import { PlacesContext } from './NavRail.tsx';

function Words({ flight }: { flight: RecentFlight }) {
  const meta = [shortDate(flight.startedAt), flight.scenario ? kindNames[switchesOf(flight.scenario).kind] : null, flight.status === 'completed' ? null : 'ended incomplete'];
  return (
    <>
      {flight.from ? <b>{flight.from}</b> : 'Recorded by itself'}
      {flight.to && <> to <b>{flight.to}</b></>}
      <span>{meta.filter(Boolean).map((m) => ` · ${m}`).join('')}</span>
    </>
  );
}

/** The last three flights, one press from their debrief. Left out when the flight file can't be read: an empty list would claim there are none. */
export function RecentFlights({ recent, onOpen }: { recent: RecentFlight[] | null; onOpen: (flightId: string) => void }) {
  const openPage = useContext(PlacesContext);
  if (!recent) return null;
  return (
    <section className="fx-recent" aria-labelledby="recent-title">
      <h2 className="fx-cap" id="recent-title">Recent</h2>
      <div className="fx-recent__list">
        {recent.length === 0 && <span className="fx-recent__none">No flights yet</span>}
        {recent.slice(0, 3).map((flight) => (flight.status === 'completed'
          ? <button type="button" className="fx-recent__item" key={flight.id} onClick={() => onOpen(flight.id)}><Words flight={flight} /></button>
          // There is no debrief of a flight that did not finish.
          : <span className="fx-recent__item" key={flight.id}><Words flight={flight} /></span>))}
      </div>
      {recent.length > 0 && <button type="button" className="fx-link" onClick={() => openPage('logbook')}>Logbook<Icon name="chevron-right" /></button>}
    </section>
  );
}
