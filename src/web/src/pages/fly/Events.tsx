// The events: the airline's list, the network's list, and the globe with their airports. It is under Fly and leads back there. A press on an
// airport turns the globe to it and says its events; what the globe shows stands in the lists too. During a flight it only looks.
import { globe as globeWords, words, type EventsLink, type EventsPart, type EventsRow, type EventsSay } from '../../stage/events.ts';
import { useTools } from '../../tools.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Sentence } from '../../ui/base/Sentence.tsx';
import { EventList } from '../../ui/data/EventList.tsx';
import { Globe } from '../../ui/data/Globe.tsx';
import { AppShell } from '../../ui/shell/AppShell.tsx';
import { Head } from '../Frame.tsx';
import type { PageProps } from '../registry.ts';
import { useEventsPage } from './useEventsPage.ts';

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
        {whose && (whose.all ? <Button kind="link" press="evt.all" onPress={() => onWhose(false)}>{words.mine}</Button> : <Button kind="link" press="evt.all" onPress={() => onWhose(true)}>{words.all}</Button>)}
        {read && (
          <p className="wl-page-events__read" data-v="evt.read">
            <span>{read}</span>
            {again && <Button kind="link" beside press={again.press} name={`${again.text}: ${title}`} disabled={lost} onPress={() => onPress(again)}>{again.text}</Button>}
          </p>
        )}
      </div>
      {beside && <div data-v="evt.state"><Sentence tone={beside.reads ? 'working' : 'plain'} icon={beside.reads ? 'calendar' : undefined} work={!lost}>{beside.text}</Sentence></div>}
      {state && <State said={state} lost={lost} onPress={onPress} />}
      <EventList rows={rows.map(({ link, page: _, ...row }) => ({ ...row, ...(link && (__TABLET__ ? { opens: true, off: lost } : { href: link })) }))} picked={picked} onPick={onPick} onOpen={(row) => onOpen(rows.find((r) => r.id === row)!)} press={PRESS} />
      {none && <p className="wl-page-events__quiet">{none}</p>}
      {more && <p className="wl-page-events__quiet">{more}</p>}
    </section>
  );
}

function Events({ told, lost, place, actions, still, nav }: PageProps) {
  const { page, picked, turned, picture, said, flights, show, pick, onOpen, onPress, onWhose, back, fly } = useEventsPage({ told, lost, actions, still }), own = { lost, picked, onPick: pick, onOpen, onPress, onWhose }, g = page?.globe;
  return (
    <div className="wl-root">
      <AppShell title={words.title} place={place} nav={nav} header={<Head told={told} lost={lost} />}>
        <div className="wl-page-events">
          <div className="wl-page-events__top">
            <div><Button kind="link" icon="chevron-left" press="evt.back" onPress={back}>{words.back}</Button></div>
            <p className="wl-page-events__title" aria-hidden="true">{words.title}</p>
            {page && page.way.length > 0 && <p className="wl-page-events__way" data-v="evt.way">{words.way} {page.way.map((w, i) => <span key={w.id}>{i > 0 && '; '}<b className="wl-page-events__on">{w.name}</b> {w.where}</span>)}.</p>}
          </div>
          {said && <div className="wl-page-events__top"><State said={said} lost={lost} onPress={onPress} /></div>}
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
              {flights && <div><Button kind="quiet" press="evt.flights" onPress={() => fly(flights)}>{`Flights to ${flights}`}</Button></div>}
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
