// The events: the airline's list, the network's list, and the globe with their airports. It is under Fly and leads back there. A press on an
// airport turns the globe to it and says its events; what the globe shows stands in the lists too. During a flight it only looks.
import { useContext, useEffect, useMemo, useRef, useState } from 'react';
import { PlacesContext } from '../../components/NavRail.tsx';
import { screenStage } from '../../flightScreen.ts';
import { servedAirports } from '../../events.ts';
import { SITE } from '../../oldNames.ts';
import { airlineOff as eventsOff, eventsPage, flightNow, globe as globeWords, goesTo, loading, words, type EventsLink, type EventsPart, type EventsRow, type EventsSay } from '../../stage/events.ts';
import { answered, done, noStart, StartContext } from '../../startView.ts';
import type { AirlineLists } from '../../state.ts';
import { useTools } from '../../tools.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { EventList } from '../../ui/data/EventList.tsx';
import { Globe } from '../../ui/data/Globe.tsx';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import { useEventsReads } from '../../useEventsReads.ts';
import { live } from '../../wire/select.ts';
import { Head } from '../Frame.tsx';
import { useInfo } from '../logbook/useNames.ts';
import { useOutside } from '../outside.tsx';
import type { PageProps } from '../registry.ts';

const PRESS = { airport: 'evt.pick', open: 'evt.site' };
type Go = (link: EventsLink) => void;

const Links = ({ links, lost, onPress }: { links: EventsLink[]; lost: boolean; onPress: Go }) => <>{links.map((l) => <Button key={l.does} kind="link" press={l.press} disabled={lost} onPress={() => onPress(l)}>{l.text}</Button>)}</>;
const State = ({ said, lost, onPress }: { said: EventsSay; lost: boolean; onPress: Go }) => (
  <div className="wl-page-events__state" data-v="evt.state">
    <Sentence tone={said.reads ? 'working' : 'plain'} icon={said.reads ? 'calendar' : undefined} work={!lost}>{said.text}</Sentence>
    {said.links.length > 0 && <div className="wl-page-events__links"><Links links={said.links} lost={lost} onPress={onPress} /></div>}
  </div>
);

function Part({ part, id, lost, picked, onPick, onOpen, onPress, whose, onWhose }: {
  part: EventsPart; id: 'airline' | 'network'; lost: boolean; picked: string | null; onPick: (code: string) => void; onOpen: (row: EventsRow) => void; onPress: Go;
  /** Whether every event of the network is listed; null where there is no such choice. */
  whose: { all: boolean } | null; onWhose: (all: boolean) => void;
}) {
  const { title, read, again, beside, state, rows, none, more } = part;
  return (
    <section className="wl-page-events__part" aria-labelledby={`events-${id}`} data-v={`evt.${id}`}>
      <div className="wl-page-events__head">
        <h2 className="wl-page-events__name" id={`events-${id}`}>{title}</h2>
        {whose && <Button kind="link" press="evt.all" onPress={() => onWhose(!whose.all)}>{whose.all ? words.mine : words.all}</Button>}
        {read && (
          <p className="wl-page-events__read" data-v="evt.read">
            <span>{read}</span>
            {again && <Button kind="link" beside press={again.press} name={`${again.text}: ${title}`} disabled={lost} onPress={() => onPress(again)}>{again.text}</Button>}
          </p>
        )}
      </div>
      {beside && <div data-v="evt.state"><Sentence tone={beside.reads ? 'working' : 'plain'} icon={beside.reads ? 'calendar' : undefined} work={!lost}>{beside.text}</Sentence></div>}
      {state && <State said={state} lost={lost} onPress={onPress} />}
      <EventList rows={rows.map(({ link, page: _, ...row }) => ({ ...row, ...(link && (__TABLET__ ? { opens: true } : { href: link })) }))} picked={picked} onPick={onPick} onOpen={(row) => onOpen(rows.find((r) => r.id === row)!)} press={PRESS} />
      {none && <p className="wl-page-events__quiet">{none}</p>}
      {more && <p className="wl-page-events__quiet">{more}</p>}
    </section>
  );
}

/** What the core holds of the airline's flights, for the airports it serves. Nothing is read at the airline for it. */
function useHeld(look: () => Promise<AirlineLists>, wanted: boolean, stamp: string | undefined): AirlineLists | null {
  const [held, setHeld] = useState<AirlineLists | null>(null), now = useRef(look);
  now.current = look;
  useEffect(() => {
    if (!wanted) return undefined;
    let gone = false;
    now.current().then((v) => { if (!gone) setHeld(v); }, () => {});
    return () => { gone = true; };
  }, [wanted, stamp]);
  return wanted ? held : null;
}

function Events({ told, lost, place, actions, still, nav }: PageProps) {
  const { draft, reads, events: across } = useContext(StartContext) ?? noStart, go = useContext(PlacesContext), press = actions.press, outside = useOutside(actions), infoOf = useInfo();
  const calls = useMemo(() => ({
    events: reads.events, readEvents: (again: boolean) => answered<unknown>(press('fly.events.read.airline', { again }), async () => undefined), readNetworkEvents: () => answered<unknown>(press('fly.events.read.network'), async () => undefined),
  }), [press, reads.events]);
  const lists = told.lists, set = told.setup, offer = live.offer(told), flightOpen = !offer, connected = set.airline === 'saved', may = connected && !!set.bookForMe && (!!lists || flightOpen);
  const held = useHeld(reads.view, may, lists?.version), from = useEventsReads(calls, lists?.version), { view } = from;
  const signedIn = live.sessions(told)?.[SITE.airline] === 'signedIn', off = !!view && eventsOff(told, view);
  // As the page opens, and once the pilot has signed in: the core reads only where it holds none, or old ones. Never during a flight.
  const asked = useRef<string | null>(null), ask = may && !flightOpen && !lost && !!view && !off ? `${signedIn}` : null;
  useEffect(() => {
    if (ask === null || asked.current === ask || (asked.current !== null && !signedIn)) return;
    asked.current = ask;
    from.readAirline(false);
  });

  const [all, setAll] = useState(false), [turned, setTurned] = useState(0), picture = useRef<HTMLElement>(null), airline = held?.airline?.name ?? live.listsAirline(told)?.name ?? null;
  const flight = flightOpen ? flightNow(told, screenStage(told)) : across?.flight ?? null, home = held?.open?.listCode ?? held?.from ?? null;
  const served = servedAirports(held?.flights ?? [], home, offer?.flown ?? [], offer?.plan ?? null);
  const page = view && eventsPage({
    s: told, view, flight, served, airline, connected, reads: may, flightOpen, signedIn, refused: from.refused, waits: from.waits, networkReading: from.networkReading, all, picked: across?.airport ?? null, infoOf, silent: lost || from.failed || from.retrying,
  });
  const show = (code: string) => across?.show(code);
  // Beside a long list, and under it on a phone, the globe may be out of sight.
  const pick = (code: string) => { show(code); setTurned(turned + 1); picture.current?.scrollIntoView?.({ block: 'nearest', behavior: still ? 'auto' : 'smooth' }); };
  const refused = (e: Error) => from.refuse('airline', e);
  const presses: Record<EventsLink['does'], (link: EventsLink) => void> = {
    connect: ({ plugin }) => go('settings', { plugin }), plugin: ({ plugin }) => go('settings', { plugin, switched: true }), flows: () => go('flows'), read: () => from.readAirline(true), again: () => from.readAirline(true), network: from.readNetwork, load: from.again,
    signIn: () => { done(press('fly.signIn', { site: SITE.airline })).catch(refused); }, open: () => { done(press('fly.airline.open')).catch(refused); }, window: () => { done(press('fly.lists.show')).catch(refused); },
  };
  const onPress: Go = (link) => presses[link.does](link), onOpen = (row: EventsRow) => void outside('evt.site', { page: row.page });
  const own = { lost, picked: across?.airport ?? null, onPick: pick, onOpen, onPress, onWhose: setAll }, g = page?.globe, to = g && goesTo(told, set, draft, held);
  return (
    <div className="wl-root">
      <AppShell title={words.title} place={place} nav={nav} header={<Head told={told} lost={lost} />}>
        <div className="wl-page-events">
          <div className="wl-page-events__top">
            <div><Button kind="link" icon="chevron-left" press="evt.back" onPress={() => across?.back()}>{words.back}</Button></div>
            <p className="wl-page-events__title" aria-hidden="true">{words.title}</p>
            {page && page.way.length > 0 && <p className="wl-page-events__way" data-v="evt.way">{words.way} {page.way.map((w, i) => <span key={w.id}>{i > 0 && '; '}<b>{w.name}</b> {w.where}</span>)}.</p>}
          </div>
          {(!page || from.failed || from.retrying) && <div className="wl-page-events__top"><State said={loading(from.failed)} lost={lost} onPress={onPress} /></div>}
          {page && (
            <div className="wl-page-events__lists">
              <Part {...own} part={page.airline} id="airline" whose={null} />
              <Part {...own} part={page.network} id="network" whose={page.whose} />
            </div>
          )}
          {g && (
            <section className="wl-page-events__globe" aria-label={words.globe} ref={picture} data-v="evt.globe">
              <Globe {...globeWords} places={g.places} kinds={g.kinds} lines={g.lines} value={g.value} said={g.said} signs={g.signs} asked={turned} onChoose={show} />
              {g.missing && <p className="wl-page-events__quiet">{g.missing}</p>}
              {to && <div><Button kind="quiet" press="evt.flights" onPress={() => across?.fly(g.value)}>{`Flights to ${g.value}`}</Button></div>}
            </section>
          )}
        </div>
      </AppShell>
    </div>
  );
}

export default function EventsPage(props: PageProps) {
  // The names in its sentences come with the catalogue, after the first picture.
  useTools();
  return <Events {...props} />;
}
