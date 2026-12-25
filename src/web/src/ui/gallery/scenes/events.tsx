import scenes from '../../../../../../design-system/line/scenes/events.json';
import { Button } from '../../base/Button.tsx';
import { Sentence } from '../../base/Sentence.tsx';
import { EventList, type ListedEvent } from '../../data/EventList.tsx';
import { Globe, type GlobeProps } from '../../data/Globe.tsx';
import { AppShell } from '../../shell/AppShell.tsx';
import { Header } from '../../shell/Header.tsx';
import { NavRail, type Place } from '../../shell/NavRail.tsx';
import { apart } from '../apart.ts';
import { clockInHead, moreInBar, moreInHead } from '../more.tsx';

/**
 * The page of the events, from data that was worked out once: `full` and `all` with the four of the drawing, `none`, `unread`, `failed`, `waits`
 * while nothing may be read, `off` with both plugins off, `long`, `flight` during one, `reading` and `gone` before anything is there.
 * pages/fly/eventsScene.test.ts holds the data and the drawing to the page.
 */
interface Press { does: string; text: string; press: string }
interface Say { text: string; reads: boolean; links: Press[] }
interface Part { title: string; read: string | null; again: Press | null; beside: { text: string; reads: boolean } | null; state: Say | null; rows: (ListedEvent & { link: string | null; page: string[] })[]; none: string | null; more: string | null }
interface Drawn {
  header: { callsign?: string | null; from?: string | null; to?: string | null; free?: string | null; meta?: string; clock: string };
  page: { way: { id: string; name: string; where: string }[]; airline: Part; network: Part; whose: { all: boolean } | null; globe: (Pick<GlobeProps, 'places' | 'kinds' | 'lines' | 'value' | 'said' | 'signs'> & { missing: string | null }) | null } | null;
  said: Say | null; flights: string | null; picked: string | null;
}
const { places, words, globe, drawn } = scenes as unknown as { places: Place[]; words: Record<string, string>; globe: Pick<GlobeProps, 'label' | 'keys' | 'larger' | 'smaller' | 'head' | 'empty' | 'press'>; drawn: Record<string, Drawn> };
// What moves is the sign of a reading, whose own scene (Sentence) keeps its still picture.
export const views = Object.keys(drawn), stillElsewhere = true;
/** The whole ones at all sizes, the others where a page is wide and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'full' && v !== 'flight').map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

const none = () => {};
const Links = ({ of }: { of: Press[] }) => <>{of.map((l) => <Button key={l.does} kind="link" press={l.press} onPress={none}>{l.text}</Button>)}</>;
const State = ({ said }: { said: Say }) => (
  <div className="wl-page-events__state" data-v="evt.state">
    <Sentence tone={said.reads ? 'working' : 'plain'} icon={said.reads ? 'calendar' : undefined}>{said.text}</Sentence>
    {said.links.length > 0 && <div className="wl-page-events__links"><Links of={said.links} /></div>}
  </div>
);
const List = ({ part: { title, read, again, beside, state, rows, none: no, more }, id, picked, whose }: { part: Part; id: string; picked: string | null; whose: { all: boolean } | null }) => (
  <section className="wl-page-events__part" aria-labelledby={`events-${id}`} data-v={`evt.${id}`}>
    <div className="wl-page-events__head">
      <h2 className="wl-page-events__name" id={`events-${id}`}>{title}</h2>
      {whose && (whose.all ? <Button kind="link" press="evt.all" onPress={none}>{words.mine}</Button> : <Button kind="link" press="evt.all" onPress={none}>{words.all}</Button>)}
      {read && <p className="wl-page-events__read" data-v="evt.read"><span>{read}</span>{again && <Button kind="link" beside press={again.press} name={`${again.text}: ${title}`} onPress={none}>{again.text}</Button>}</p>}
    </div>
    {beside && <div data-v="evt.state"><Sentence tone={beside.reads ? 'working' : 'plain'} icon={beside.reads ? 'calendar' : undefined}>{beside.text}</Sentence></div>}
    {state && <State said={state} />}
    <EventList rows={rows.map(({ link, page: _, ...row }) => ({ ...row, ...(link && { href: `https://${link}` }) }))} picked={picked} onPick={none} onOpen={none} press={{ airport: 'evt.pick', open: 'evt.site' }} />
    {no && <p className="wl-page-events__quiet">{no}</p>}
    {more && <p className="wl-page-events__quiet">{more}</p>}
  </section>
);

export default function Scene({ view = 'full' }: { view?: string }) {
  const { header: { callsign, from, to, free, meta, clock }, page, said, flights, picked } = drawn[view], g = page?.globe;
  return (
    <div className="wl-root">
      <AppShell title={words.title} place="pc" nav={<NavRail places={places} value="fly" onPick={none} press="nav.place" label="Places" mark="wayPoint" more={moreInBar} />}
        header={<Header callsign={callsign ?? undefined} meta={meta} clock={clock} old={false} clockMore={clockInHead} more={moreInHead} route={from && to ? <><b>{from}</b> to <b>{to}</b></> : from ? <b>{from}</b> : free} />}>
        <div className="wl-page-events">
          <div className="wl-page-events__top">
            <div><Button kind="link" icon="chevron-left" press="evt.back" onPress={none}>{words.back}</Button></div>
            <p className="wl-page-events__title" aria-hidden="true">{words.title}</p>
            {page && page.way.length > 0 && <p className="wl-page-events__way" data-v="evt.way">{words.way} {page.way.map((w, i) => <span key={w.id}>{i > 0 && '; '}<b className="wl-page-events__on">{w.name}</b> {w.where}</span>)}.</p>}
          </div>
          {said && <div className="wl-page-events__top"><State said={said} /></div>}
          {page && <div className="wl-page-events__lists"><List part={page.airline} id="airline" picked={picked} whose={null} /><List part={page.network} id="network" picked={picked} whose={page.whose} /></div>}
          {g && (
            <section className="wl-page-events__globe" aria-label={words.globe} data-v="evt.globe">
              <Globe {...globe} places={g.places} kinds={g.kinds} lines={g.lines} value={g.value} said={g.said} signs={g.signs} onChoose={none} />
              {g.missing && <p className="wl-page-events__quiet">{g.missing}</p>}
              {flights && <div><Button kind="quiet" press="evt.flights" onPress={none}>{`Flights to ${flights}`}</Button></div>}
            </section>
          )}
        </div>
      </AppShell>
    </div>
  );
}

/** Nothing is wider than its place or lies on another part, the lists come before the globe, and each kind on it has its own shape. */
export function check(view = 'full'): string[] {
  const main = document.querySelector('main')!, at = main.getBoundingClientRect(), wrong = apart(), { page } = drawn[view];
  if (main.scrollWidth > main.clientWidth) wrong.push(`the page is ${main.scrollWidth - main.clientWidth} px wider than its place`);
  for (const e of main.querySelectorAll('.wl-page-events *:not(svg *)')) { const box = e.getBoundingClientRect(); if (box.width > 1 && !e.closest('.wl-said, table') && box.right > at.left + main.clientWidth + 1) wrong.push(`"${(e.textContent || e.className).slice(0, 40)}" ends outside the page`); }
  const parts = [...main.querySelectorAll('.wl-page-events__top, .wl-page-events__part, .wl-page-events__globe')].map((e) => ({ name: e.className, b: e.getBoundingClientRect() }));
  for (const [i, one] of parts.entries()) for (const two of parts.slice(i + 1)) if (Math.min(one.b.right, two.b.right) - Math.max(one.b.left, two.b.left) > 1 && Math.min(one.b.bottom, two.b.bottom) - Math.max(one.b.top, two.b.top) > 1) wrong.push(`${one.name} and ${two.name} lie on each other`);
  const [lists, round] = ['.wl-page-events__lists', '.wl-page-events__globe'].map((s) => main.querySelector(s)?.getBoundingClientRect());
  if (lists && round && (innerWidth <= 1000 ? round.top < lists.bottom : round.left < lists.right)) wrong.push('the globe is not beside the lists, or under them in a narrow window');
  if (!page?.globe) return wrong;
  // By what is drawn, without its colour: the kind of shape, and whether it is filled.
  const shapes = new Map([...main.querySelectorAll<SVGElement>('.wl-globe__sight .wl-globe__place')].map((p) => [p.dataset.kind, `${p.tagName}${getComputedStyle(p).stroke === 'none' ? '' : ' ring'}`]));
  shapes.delete('airport');
  if (new Set(shapes.values()).size !== shapes.size) wrong.push(`two kinds have the same shape: ${[...shapes].join(' ')}`);
  const named = main.querySelectorAll('.wl-chart__key li, .wl-chart__key > *').length;
  if (named < shapes.size) wrong.push(`the key names ${named} of ${shapes.size} kinds`);
  return wrong;
}
