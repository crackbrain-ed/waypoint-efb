import { useContext, useEffect, useRef, useState, type ReactNode } from 'react';
import { sameRow } from '../airlineRows.ts';
import { airportLine, airportNames } from '../airports.ts';
import type { ListCalls, PlanPost, StartRequest } from '../answer.ts';
import { airlineState, passLines, rowBadges, type PassLine, type RowBadge } from '../events.ts';
import {
  airlineMeta, airportSays, airlineName, airlineSays, chainFor, durationWords, filterGroups, fleetGroups, flownMeta, hoursWords, ownGroups,
  planElsewhere, planMeta, pressWords, pressed, readWords, rowAirline, simAirport, simNear, simTells, type AircraftChoice, type AircraftGroup, type ChainStep,
} from '../flyModel.ts';
import { AirlinePicker } from './AirlinePicker.tsx';
import { hereRow, jumpseatOver, jumpseatSays, read as readAgain, type JumpseatPress } from '../jumpseat.ts';
import { SITE } from '../oldNames.ts';
import { readingWords } from '../reading.ts';
import type { ListsAt, MadePlan, ProfileChoice, ProfilesView, SessionSite, Snapshot } from '../state.ts';
import { cleanCallsign, cleanDeparture, cleanRegistration, inWords, minutesFrom, type StartDraft, type TypedEnd } from '../startFields.ts';
import { HeldFly } from '../startView.ts';
import { bookLine, flyLines, hints } from '../tips.ts';
import { toolNames } from '../tools.ts';
import { usePageBanners } from '../useClosing.ts';
import { useFly, type Fly } from '../useFly.ts';
import { PopupsContext, usePopups } from '../usePopups.ts';
import { DEFAULT_PROFILE } from '../useProfiles.ts';
import { useCrashLine } from '../useReport.ts';
import { useUpdatePrompt } from '../useUpdatePrompt.ts';
import { kindIcons, kindName, networkOf, scenarioFor, type BannerText, type FlightKind } from '../viewModel.ts';
import { AirportField } from './AirportField.tsx';
import { AirportName, type Choice } from './AirportSuggest.tsx';
import { Banner } from './Banner.tsx';
import { EventsPanel } from './EventsPanel.tsx';
import { PcLink } from './OnThePc.tsx';
import { useSetup, type SetupCalls } from './FirstRun.tsx';
import { StartHeader } from './Header.tsx';
import { Hint } from './Tip.tsx';
import { Icon } from './Icon.tsx';
import { SILENT } from '../lost.ts';
import { NavRail } from './NavRail.tsx';
import { Reading, Ring, Status } from './Reading.tsx';
import { ReadLine } from './ReadLine.tsx';
import { RecentFlights } from './RecentFlights.tsx';
import { ScenarioCards, useNarrow } from './ScenarioCards.tsx';
import { Select } from './Select.tsx';

const listWords: Partial<Record<ListsAt, string>> = {
  reading: readingWords('flights'),
  none: 'Not read yet.',
  chooseAirline: 'vAMSYS asks which airline.',
  robotCheck: 'vAMSYS asks whether you are a person.',
  unreadable: "wayPoint can't read this page of vAMSYS. It shows the window there.",
  noAnswer: "Your airline's site didn't answer.",
  noWindow: "wayPoint can't open its window on this PC.",
  signedOut: "You're signed out of vAMSYS.",
  // The core's sentence of the plugin stands there.
  notInUse: "Your airline's plugin does not work.",
};

/** A group of the one list, with its caption and tag. */
function Group({ title, tag, icon, hint, children }: { title: string; tag?: string; icon?: string; hint?: string; children: ReactNode }) {
  return (
    <section className="fx-group">
      <div className="fx-group__head">
        <h2 className="fx-cap">{title}</h2>
        {tag && <span className="fx-tag">{icon && <Icon name={icon} />}{tag}</span>}
      </div>
      {hint && <Hint>{hint}</Hint>}
      <ul className="fx-rows">{children}</ul>
    </section>
  );
}

function Row({ time, code, name, meta, dur, checked, onPick, badges }: {
  time: string | null; code: string; name?: string | null; meta: string; dur: string | null; checked: boolean; onPick: () => void; badges?: RowBadge[];
}) {
  return (
    <li>
      <button type="button" className={time === null ? 'fx-row fx-row--untimed' : 'fx-row'} role="radio" aria-checked={checked}
        // A field that is left widens the list again: not before the press has landed on this row.
        onMouseDown={(e) => e.preventDefault()} onClick={(e) => { e.currentTarget.focus(); onPick(); }}>
        {time !== null && <span className="fx-row__time">{time}</span>}
        <span className="fx-row__main">
          <span className="fx-row__name"><b>{code}</b>{name ? <span>{name}</span> : <AirportName code={code} className="fx-row__airport" />}</span>
          <span className="fx-row__meta">{meta}</span>
          {badges && badges.length > 0 && (
            <span className="wp-event-badges">
              {badges.map((b, i) => <span key={i} className="wp-event-badge" data-kind={b.kind} title={b.title} aria-label={`${b.words}: ${b.title}`}>{b.words}</span>)}
            </span>
          )}
        </span>
        <span className="fx-row__dur">{dur ?? ''}</span>
      </button>
    </li>
  );
}

const lineIcons: Record<PassLine['kind'], string> = { airline: 'award', restriction: 'needs-you', network: 'calendar', atc: 'radio-tower' };

/** What the pass says of events and ATC; nothing when nothing can be read. */
export function PassEvents({ lines }: { lines: PassLine[] }) {
  if (lines.length === 0) return null;
  return (
    <ul className="wp-pass-events" aria-label="Events and ATC">
      {lines.map((l, i) => (
        <li key={i} className="wp-pass-events__line" data-kind={l.kind}>
          <Icon name={lineIcons[l.kind]} />
          {__TABLET__ && l.link && l.page ? <PcLink page={l.page}>{l.words}</PcLink> : !__TABLET__ && l.link ? <a href={l.link} target="_blank" rel="noreferrer">{l.words}</a> : <span>{l.words}</span>}
        </li>
      ))}
    </ul>
  );
}

/** A quiet row: Connect vAMSYS, or where the reading stands, with the one press that helps. Without an icon wayPoint reads. */
function QuietRow({ icon, title, line, press, children }: {
  icon: string | null; title: string; line: string; press?: { words: string; onPress: () => void } | null; children?: ReactNode;
}) {
  return (
    <li>
      <div className="fx-row fx-row--quiet fx-row--connect" role="status">
        {icon ? <Icon name={icon} /> : <Ring />}
        <span className="fx-row__main"><span>{title}</span><span className="fx-row__meta">{line}</span></span>
        {press ? <button type="button" className="wp-button wp-button--sm" onClick={press.onPress}>{press.words}</button> : children ?? <span />}
      </div>
    </li>
  );
}

/** One list of aircraft: registration and type together. */
function AircraftList({ label, groups, chosen, reads, says, note, pick, children }: {
  label: string; groups: AircraftGroup[]; chosen: string; reads: boolean; says: string | null; note: string; pick: (c: AircraftChoice) => void; children?: ReactNode;
}) {
  const [text, setText] = useState('');
  const shown = filterGroups(groups, text);
  return (
    <div className="fx-acpick" role="dialog" aria-label={label} id="fly-aircraft-list">
      <label className="fx-find"><Icon name="search" />
        <input type="text" placeholder="Registration or type" aria-label="Find an aircraft" value={text} autoFocus onChange={(e) => setText(e.target.value)} />
      </label>
      {says && <Status reads={reads} className="fx-acpick__note">{says}</Status>}
      <div role="radiogroup" aria-label="Aircraft">
        {shown.map((g) => (
          <div key={g.title}>
            <p className="fx-acpick__group fx-cap">{g.title} {g.note && <span>{g.note}</span>}</p>
            {g.choices.map((c) => (
              <button type="button" className="fx-ac" role="radio" key={`${c.airframe ?? ''}${c.registration}`} aria-checked={c.registration === chosen}
                aria-disabled={c.held || undefined} data-tone={c.held ? 'held' : undefined} onClick={() => { if (!c.held) pick(c); }}>
                <Icon name="check" /><b>{c.registration}</b><span>{[c.type ?? 'type not known', c.note].filter(Boolean).join(' · ')}</span>
              </button>
            ))}
          </div>
        ))}
        {!says && shown.length === 0 && <p className="fx-acpick__note">No aircraft matches.</p>}
      </div>
      {children}
      <p className="fx-acpick__note">{note}</p>
    </div>
  );
}

/** The SimBrief profiles of the aircraft: its default first, then those of SimBrief's list, then the pilot's own. */
function ProfileList({ view, says, chosen, pick, registration }: { view: ProfilesView; says: string | null; chosen: string; pick: (id: string) => void; registration: string }) {
  const [text, setText] = useState('');
  const words = text.toLowerCase().split(/\s+/).filter(Boolean);
  const fits = (p: ProfileChoice) => words.every((w) => p.name.toLowerCase().includes(w));
  const groups = [{ title: 'SimBrief profiles', of: view.listed.filter(fits) }, { title: 'Your saved airframes', of: view.saved.filter(fits) }].filter((g) => g.of.length > 0);
  const choice = (p: ProfileChoice) => (
    <button type="button" className="fx-ac fx-ac--name" role="radio" key={p.id} aria-checked={p.id === chosen} onClick={() => pick(p.id)}>
      <Icon name="check" /><span>{p.name}</span>
    </button>
  );
  return (
    <div className="fx-acpick" role="dialog" aria-label={`SimBrief profile for ${registration}`} id="fly-profile-list">
      {view.listed.length + view.saved.length > 7 && (
        <label className="fx-find"><Icon name="search" />
          <input type="text" placeholder="Search the profiles" aria-label="Find a SimBrief profile" value={text} autoFocus onChange={(e) => setText(e.target.value)} />
        </label>
      )}
      <div role="radiogroup" aria-label="SimBrief profile">
        {choice({ id: DEFAULT_PROFILE, name: 'Default' })}
        {groups.map((g) => <div key={g.title}><p className="fx-acpick__group fx-cap">{g.title}</p>{g.of.map(choice)}</div>)}
        {words.length > 0 && groups.length === 0 && <p className="fx-acpick__note">No profile matches.</p>}
      </div>
      <p className="fx-acpick__note">{says ?? 'Weights and fuel figures for one add-on aircraft. Pick the one you fly. Remembered for this aircraft.'}</p>
    </div>
  );
}

function Chain({ steps, muted }: { steps: ChainStep[]; muted?: boolean }) {
  return (
    <ol className={muted ? 'fx-chain fx-chain--muted' : 'fx-chain'} aria-label="What Dispatch does">
      {steps.map((s, i) => (
        <li key={s.id} data-state={s.state}>
          {/* The check is the word "done": with no fact beside it, only a screen reader hears the word. */}
          <span className="fx-chain__mark">{s.state === 'done' ? <><Icon name="check" />{!s.tool && <span className="wp-visually-hidden">Done</span>}</> : i + 1}</span>
          <span className="fx-chain__name">{s.name}</span>
          <span className="fx-chain__tool">{s.tool}</span>
        </li>
      ))}
    </ol>
  );
}
export { Chain };

/** The SimBrief plan already made, as one card: used as it is, or let go of again. */
function PlanCard({ plan, used, otherFlight, now, offer, from, near, use, badges, waits, again }: {
  /** With `otherFlight` the plan in use was `before`, and this newer one is not that flight. */
  plan: MadePlan; used: boolean; otherFlight: Fly['otherFlight']; now: string; offer: Snapshot['offer'];
  /** Where Start puts the aircraft (never the last landing while the sim tells), and every airport near it in the sim. */
  from: Fly['offered']; near: string[]; use: (on: boolean) => void; badges: RowBadge[]; waits: string | null; again: () => void;
}) {
  const elsewhere = planElsewhere(plan, from, near);
  const look = offer?.planLook;
  return (
    <section className="fx-group fx-plan" aria-label="Your SimBrief plan" data-used={used || undefined}>
      <div className="fx-group__head">
        <h2 className="fx-cap">Your SimBrief plan</h2>
        <span className="fx-tag"><Icon name="file" />{used ? 'In use' : 'Already made'}</span>
      </div>
      <div className="fx-plan__card">
        <p className="fx-plan__route"><b>{plan.from}</b> to <b>{plan.to}</b>{plan.callsign && <span>{plan.callsign}</span>}</p>
        <p className="fx-row__meta">{planMeta(plan, now)}</p>
        <ReadLine readAt={look?.readAt} now={now} reads={look?.state === 'checking' && 'plan'} wait={waits} name="your SimBrief plan" again={again} />
        {look?.state === 'failed' && <p className="fx-row__meta" role="status">{look.message ?? 'SimBrief gave no plan.'}</p>}
        {badges.length > 0 && (
          <p className="wp-event-badges">
            {badges.map((b, i) => <span key={i} className="wp-event-badge" data-kind={b.kind} title={b.title}>{b.words}</span>)}
          </p>
        )}
        {elsewhere && <p className="fx-plan__warn"><Icon name="needs-you" />{elsewhere}</p>}
        {otherFlight && (
          <p className="fx-plan__warn" role="status"><Icon name="needs-you" />{
            `This is SimBrief's latest plan now. ${otherFlight.before ? `You were using the one from ${otherFlight.before.from} to ${otherFlight.before.to}.` : 'It is not the one you were using.'}`}</p>
        )}
        <button type="button" className="wp-button wp-button--sm" onClick={() => use(!used)}>{used ? "Don't use it" : 'Use this plan'}</button>
        {otherFlight && <button type="button" className="wp-button wp-button--sm wp-button--ghost" onClick={() => use(false)}>Don't use it</button>}
      </div>
    </section>
  );
}

/** What a free flight has none of; the pass says so before and after Dispatch. */
export function NoneFacts() {
  return (
    <dl className="fx-facts">
      {['Booking', 'Plan', 'Network'].map((name) => <div key={name}><dt>{name}</dt><dd><span className="fx-fact">None</span></dd></div>)}
    </dl>
  );
}

/** The account a scenario is made with is missing: what it gives, the one press, and the ways to fly without it. */
function ConnectCard({ title, line, gains, press, others }: {
  title: string; line: string; gains: string[]; press: { words: string; go: () => void }; others?: ReactNode;
}) {
  return (
    <>
      <section className="fx-connect" aria-label={title}>
        <span className="wp-icon-tile"><Icon name="plug" /></span>
        <h3>{title}</h3>
        <p>{line}</p>
        <ul>{gains.map((g) => <li key={g}><Icon name="check" />{g}</li>)}</ul>
        <button type="button" className="wp-button wp-button--primary" onClick={press.go}><Icon name="plug" />{press.words}</button>
      </section>
      {others}
    </>
  );
}

/** Words with the airport codes between asterisks. */
const Coded = ({ words }: { words: string }) => <>{words.split('*').map((w, i) => (i % 2 ? <b key={i}>{w}</b> : w))}</>;

/** Where the airline has the pilot: read, never typed. Under it the jumpseat to where the aircraft is, pressed by the pilot only. */
function HereRow({ fly, snapshot }: { fly: Fly; snapshot: Snapshot }) {
  const { listFrom, openBooking, identity, lists, airport, lost, at } = fly;
  const airlines = airlineSays(identity);
  const here = listFrom ?? airport?.icao ?? null;
  const read = (listFrom || openBooking || !airport) && lists.view?.readAt ? readWords(lists.view.readAt, snapshot.now) : airport ? { words: airportSays(airport.at).split(', ')[1], old: true } : null;
  // The jumpseat has its own words and its own press while it is not over, and so has a page that asks something.
  const again = fly.listed && !fly.airlineOut && jumpseatOver(snapshot.jumpseat) && ['ready', 'none', 'noAnswer', 'limited'].includes(at);
  const elsewhere = openBooking ? null : fly.simElsewhere(here);
  const { jumpseat } = snapshot;
  const [other, setOther] = useState(false);
  const [to, setTo] = useState('');
  const [typing, setTyping] = useState<TypedEnd | null>(null);
  const shut = () => {
    setOther(false);
    setTo('');
    setTyping(null);
  };
  useEffect(() => { if (jumpseat?.at === 'working') shut(); }, [jumpseat?.at]);
  // The press starts from the airport of the list itself: without one the list is read again first.
  const ready = fly.at === 'ready' && !!listFrom && !openBooking && jumpseatOver(jumpseat);
  const unsure = fly.at === 'ready' && (!listFrom || !!openBooking);
  // The lists read again, or the row no longer ready: the field shuts, so it never comes back with an old airport.
  useEffect(() => { if (!ready) shut(); }, [ready]);
  useEffect(() => { if (at !== 'ready') shut(); }, [at]);
  const landedAt = fly.offered?.source === 'lastFlight' ? fly.offered.icao : null;
  const { offer, field, opener, cantTell, landed } = hereRow({
    ready, unsure, here, live: simAirport(snapshot), near: simNear(snapshot), simFlight: simTells(snapshot), landed: landedAt, opened: other,
    simOff: snapshot.sim.state === 'off', after: jumpseat?.at ?? null,
  });
  const target = field ? (typing ? typing.code : to) || null : offer?.icao ?? null;
  const said = jumpseat ? jumpseatSays(jumpseat, here, identity?.name ?? 'Your airline', snapshot.now) : null;
  const does: Record<JumpseatPress, () => void> = {
    jumpseat: () => lists.jumpseat(jumpseat!.icao), another: () => setOther(true), read: lists.again, look: fly.openAirline, show: lists.show,
    notThrough: () => lists.jumpseat(jumpseat!.icao, true),
  };
  const starts = (p: { does: JumpseatPress }) => p.does === 'another' || p.does === 'jumpseat';
  // One press reads again: the link of the read line where it stands, else the button.
  const presses = said?.presses.filter((p) => !((field || unsure) && starts(p)) && !(again && p.does === 'read') && !(openBooking && p.does === 'look')) ?? [];
  if (unsure && !again && (jumpseatOver(jumpseat) || said?.presses.some(starts)) && !presses.some((p) => p.does === 'read')) presses.push(readAgain);
  // Only a list read whole can say that there is no flight.
  const none = fly.at === 'ready' && !!lists.view && !lists.view.cut && !lists.view.flights.some((f) => (f.from ?? listFrom) === elsewhere);
  return (
    <div className="fx-here" role="group" aria-label="Where your airline has you">
      <span className="wp-icon-tile"><Icon name="map-pin" /></span>
      <div className="fx-here__main">
        {openBooking ? <><span className="fx-here__cap">You have an open booking in vAMSYS</span>
          {openBooking.from && openBooking.to && <span className="fx-here__apt"><b>{openBooking.from}</b> to <b>{openBooking.to}</b><AirportName code={openBooking.to} /></span>}</>
          : here ? <><span className="fx-here__cap">{identity?.name ?? 'Your airline'} has you at</span><span className="fx-here__apt"><b>{here}</b><AirportName code={here} /></span></>
          : <span className="fx-here__apt">{lists.view?.readAt ? 'vAMSYS does not say where you are.' : "vAMSYS has not been read yet, so wayPoint doesn't know where you are."}</span>}
        {airlines.list && (
          <div className="fx-here__airline"><span className="fx-here__cap" id="fly-airline-label">Airline</span>
            <AirlinePicker id="fly-airline" labelId="fly-airline-label" identity={identity} busy={at === 'reading'} pick={lists.switchAirline} /></div>
        )}
        {(read || again) && (
          <ReadLine who={read ? 'vAMSYS' : undefined} read={read} now={snapshot.now} reads={fly.listed && at === 'reading' && jumpseatOver(jumpseat) && !!read && 'flights'} wait={fly.waits.flights}
            name={read ? 'vAMSYS' : undefined} again={again ? lists.again : null} words={read ? 'Read again' : 'Read now'}>
            {fly.listed && at === 'reading' && !!read && <button type="button" className="wp-read-line__again" onClick={lists.show}>Show the window</button>}
          </ReadLine>
        )}
      </div>
      {said && <Status reads={said.reads && !lost} className="fx-here__says">{said.reads && lost ? SILENT : <><Coded words={said.words} />{said.as}</>}</Status>}
      {airlines.words && (
        <p className="fx-here__says" role="status" id="fly-airline-says">{airlines.words}
          {airlines.window && <> <button type="button" className="wp-read-line__again" onClick={lists.choose}>Open the window</button></>}</p>
      )}
      {jumpseatOver(jumpseat) && (elsewhere || offer) && (
        <p className="fx-here__warn" role="status"><Icon name="mismatch" /><span>vAMSYS has you at <b>{here}</b>. {
          'Your aircraft stands'} at <b>{elsewhere ?? offer!.icao}</b>.{elsewhere && none && <> No flight from <b>{elsewhere}</b> on vAMSYS.</>}</span></p>
      )}
      {landed && <p className="fx-here__hint">You landed last at <b>{landed}</b>.</p>}
      {field && (
        <AirportField id="fly-jumpseat" label="Jumpseat to" value={to} typing={typing} write={setTyping} set={(code) => { setTo(code); setTyping(null); }}
          empty={cantTell} problem={target === here ? 'vAMSYS has you there already.' : null} />
      )}
      {(field || opener || openBooking || presses.length > 0) && (
        <div className="fx-here__acts">
          {(field || offer) && (
            <button type="button" className="wp-button wp-button--sm" disabled={!target || target === here}
              onClick={() => lists.jumpseat(target!)}>{target ? `Jumpseat to ${target}` : 'Jumpseat'}</button>
          )}
          {opener && <button type="button" className="wp-button wp-button--sm wp-button--ghost" aria-expanded={other} onClick={() => (other ? shut() : setOther(true))}>{opener}</button>}
          {openBooking && <button type="button" className="wp-button wp-button--sm" onClick={fly.openAirline}>Open the booking</button>}
          {presses.map((p, i) => (
            <button type="button" key={p.does} className={`wp-button wp-button--sm${i > 0 || field || openBooking || p.does === 'show' && jumpseat!.at === 'working' ? ' wp-button--ghost' : ''}`}
              onClick={does[p.does]}>{p.words}</button>
          ))}
        </div>
      )}
    </div>
  );
}

/** Left, while the pilot books: they pick the flight in vAMSYS, in wayPoint's window. */
function AirlineBook({ fly }: { fly: Fly }) {
  const { openAirline, airport, cantList, at, off, lists, waits } = fly;
  return (
    <section className="fx-book" aria-labelledby="fx-book-title">
      <span className="wp-icon-tile"><Icon name="ticket" /></span>
      <div className="fx-book__main">
        <h2 className="fx-book__title" id="fx-book-title">Pick your flight in vAMSYS</h2>
        <p>Press Dispatch: vAMSYS opens in wayPoint's window. Pick your flight and press Create Booking there. wayPoint sees the booking, reads its plan and goes on.</p>
        {cantList && <p role="status">{at === 'limited' ? waits.flights ?? listWords.none : off ?? listWords[at]} So you pick the flight yourself this time.</p>}
        {!airport && <p>Open vAMSYS shows wayPoint which airport you are at.</p>}
      </div>
      <button type="button" className="wp-button" onClick={openAirline}>Open vAMSYS</button>
      {cantList && at !== 'noWindow' && at !== 'notInUse' && !waits.flights && <button type="button" className="wp-button" onClick={lists.again}>Read again</button>}
    </section>
  );
}

/** Left, for an airline's flight: where the airline has the pilot, and the flights from there. */
function AirlinePick({ fly, snapshot }: { fly: Fly; snapshot: Snapshot }) {
  const {
    leaves, openBooking, identity, lists, at, off, typing, eventAirport, setEventAirport, chips, eventFilter, setEventFilter, flights, pickAirline, badgesOf, row,
  } = fly;
  const state = at === 'chooseAirline' || at === 'robotCheck'
    ? <QuietRow icon="plug" title={listWords[at]!} line="Answer it in the window; wayPoint goes on by itself." press={{ words: 'Open the window', onPress: lists.show }} />
    : at === 'unreadable'
      ? <QuietRow icon="info" title={listWords[at]!} line="Do what the page asks, or read again." press={{ words: 'Read again', onPress: lists.again }} />
      : fly.silent || ((at === 'reading' || at === 'none') && fly.unread) || at === 'noAnswer' || at === 'noWindow' || at === 'notInUse'
        ? <QuietRow icon={at === 'reading' ? null : 'info'} title={fly.silent ? SILENT : off ?? listWords[at]!} line=""
          press={at === 'reading' ? { words: 'Show the window', onPress: lists.show } : null} />
        : null;
  // vAMSYS's own name of the airport where its code can't be told.
  const title = leaves || openBooking?.listName ? `Flights from ${leaves ?? openBooking!.listName}` : 'Flights';
  return (
    <>
      <HereRow fly={fly} snapshot={snapshot} />
      <div className="fx-group__head">
        <h2 className="fx-cap">{title}</h2>
        {!openBooking && <span className="fx-tag"><Icon name="ticket" />Books for you</span>}
      </div>
      {(chips.length > 0 || eventAirport) && (
        <div className="fx-filters" role="group" aria-label="Events first">
          {chips.map(([id, words]) => (
            <button type="button" key={id} className="fx-chip" data-kind={id} aria-pressed={eventFilter === id}
              onClick={() => setEventFilter(eventFilter === id ? null : id)}>{words}</button>
          ))}
          {eventAirport && (
            <button type="button" className="fx-chip" aria-pressed="true" aria-label={`To and from ${eventAirport}. Show all`} onClick={() => setEventAirport(null)}>
              <span className="fx-mono">{eventAirport}</span> <Icon name="x" />
            </button>
          )}
        </div>
      )}
      <div className="fx-list" role="radiogroup" aria-label={title}>
        <ul className="fx-rows">
          {state}
          {(at === 'ready' || !!lists.view?.flights.length) && (
            <>
              {flights.map((f) => (
                <Row key={`${f.to} ${f.callsign} ${f.departs}`} time={f.departs ?? 'Any time'} code={f.to} meta={airlineMeta(f, identity)}
                  dur={durationWords(f.duration)} checked={!!row && sameRow(f, row)} onPick={() => pickAirline(f)} badges={badgesOf(f)} />
              ))}
              {flights.length === 0 && (eventAirport && !typing.to && eventAirport !== leaves ? (
                <QuietRow icon="info" line="" title={`${identity?.name ?? 'Your airline'} has no flight ${leaves ? `between ${leaves} and` : 'to or from'} ${eventAirport}.`}>
                  <span className="wp-events__acts">
                    <button type="button" className="wp-button wp-button--sm" onClick={() => setEventAirport(null)}>Show all flights</button>
                    <button type="button" className="wp-button wp-button--sm" onClick={() => {
                      fly.pickScenario(scenarioFor('planned', fly.netOf('planned')));
                      fly.flyToEvent(eventAirport, leaves);
                      setEventAirport(null);
                    }}>Fly it with SimBrief</button>
                  </span>
                </QuietRow>
              ) : <QuietRow icon="info" title={typing.to ? 'No flight of your airline matches.' : 'Your airline lists no flights from here.'} line="" />)}
              {lists.view?.cut && <QuietRow icon="info" title="The list is longer than wayPoint keeps." line="Type To on your flight to find one." />}
            </>
          )}
        </ul>
      </div>
    </>
  );
}

/** Left, for a route of the pilot's own: the plan already made, and the routes flown before. */
function OwnPick({ fly, snapshot }: { fly: Fly; snapshot: Snapshot }) {
  const { madePlan, plan, flown, from, to, pickFlown, usePlan, events, online, served, offer } = fly;
  const look = offer?.planLook;
  const { waits } = fly;
  return (
    <>
      {fly.kind === 'planned' && !madePlan && (
        <section className="fx-book" aria-label="A plan already made">
          <span className="wp-icon-tile"><Icon name="file" /></span>
          <div className="fx-book__main">
            <h2 className="fx-book__title">Plan already made?</h2>
            <p role="status">{look?.state === 'failed' ? look.message ?? 'SimBrief gave no plan.' : 'wayPoint looks only when you press.'}</p>
          </div>
          {waits.plan ? <ReadLine now={snapshot.now} wait={waits.plan} /> : (
            <button type="button" className="wp-button" disabled={look?.state === 'checking'} aria-busy={look?.state === 'checking' || undefined} onClick={fly.checkPlan}>
              {look?.state === 'checking' ? <Reading id="plan" inside /> : 'Check SimBrief for a plan'}
            </button>
          )}
        </section>
      )}
      {madePlan && (
        <PlanCard plan={madePlan} used={!!plan} otherFlight={fly.otherFlight} now={snapshot.now} offer={offer} from={fly.offered} near={simNear(snapshot)} use={usePlan} waits={waits.plan} again={fly.checkPlan}
          badges={rowBadges(madePlan.from, madePlan.to, snapshot.now, events, online, served)} />
      )}
      {!plan && flown.length > 0 && (
        <div className="fx-list" role="radiogroup" aria-label="Flown before">
          <Group title="Flown before" hint={hints.routes}>
            {flown.map((r) => (
              <Row key={`${r.from} ${r.to}`} time={null} code={r.to} name={r.from !== from ? `from ${r.from}` : null} meta={flownMeta(r)}
                dur={hoursWords(r.blockMinutes)} checked={to === r.to && from === r.from}
                onPick={() => pickFlown(r)} badges={rowBadges(r.from, r.to, snapshot.now, events, online, served)} />
            ))}
          </Group>
        </div>
      )}
      {!plan && flown.length === 0 && (!madePlan || !!offer?.flown?.length) && (
        <div className="fx-rows fx-rows--none">
          <p className="fx-acpick__note">{offer?.flown?.length ? 'No flight before matches what you type.' : 'Nothing to pick from yet. Type From and To on your flight.'}</p>
        </div>
      )}
    </>
  );
}

/** One end of a route that is not typed: the code, its name and where it comes from. */
export function Apt({ code, says, to, tag, warn, children }: {
  code: string; says?: string | null; to?: boolean; tag?: boolean; warn?: string | null; children?: ReactNode;
}) {
  return (
    <div className={to ? 'fx-route__apt fx-route__apt--to' : 'fx-route__apt'}>
      {code.length === 4 ? <><span className="fx-route__code">{code}</span><AirportName code={code} className="fx-route__city" /></> : children}
      {says && <span className="fx-route__source">{says}{tag && <> <span className="fx-tag">plan</span></>}</span>}
      {warn && <span className="fx-route__warn"><Icon name="mismatch" />{warn}</span>}
    </div>
  );
}

/** Between fields the time keeps its place while nobody knows it, so a pick moves nothing. */
const UNTIMED = '\u00a0';

const Leg = ({ dur, children }: { dur?: string | null; children?: ReactNode }) => (
  <div className="fx-route__leg">
    {dur && <span className="fx-route__dur">{dur}</span>}
    <span className="fx-route__line"><Icon name="plane" /></span>
    {children}
  </div>
);

const focus = (id: string) => document.getElementById(id)?.focus();

/** The flights of the airline's list that match what is typed in To: under the field as well, where a phone has the list out of sight. */
function flightChoices({ flights, pickAirline }: Fly): Choice[] {
  return flights.slice(0, 40).map((f) => ({
    key: `${f.to} ${f.callsign} ${f.departs}`, code: f.to, name: airportLine(airportNames.get(f.to)), other: f.callsign,
    aside: { words: [f.departs, f.callsign].filter(Boolean).join(' · ') }, pick: () => pickAirline(f),
  }));
}

/** From and To. For a route of the pilot's own they are two fields, for an airline's flight To is one; a plan gives both. */
function Route({ fly, dur }: { fly: Fly; dur: string | null }) {
  const narrow = useNarrow();
  const { from, to, fromSays, toSays, airline, plan, kind, lacks, missingSlot, same, offered, stands, airlineOut, typing, at, flights } = fly;
  if (!airline && !plan && !lacks) {
    const missing = (slot: string) => missingSlot === slot && !same;
    return (
      <div className="fx-route fx-route--fields" role="group" aria-label="Route" key={kind}>
        <AirportField id="fly-from" label="From" value={from} set={fly.typeFrom} note={fromSays} missing={missing('from')}
          typing={typing.from} write={fly.writeFrom}
          empty={offered ? null : "wayPoint doesn't know where your aircraft stands. Type the airport."}
          restore={offered && from !== offered.icao ? { words: `Back to ${offered.icao}`, title: `Back to ${offered.icao}, ${stands}`, onPress: fly.standsAgain } : null} />
        <Leg dur={dur ?? UNTIMED}>
          <button type="button" className="wp-airport-pair__swap" aria-label="Swap From and To" title="Swap From and To" disabled={!from && !to}
            onClick={fly.swap}><Icon name="swap" /></button>
        </Leg>
        <AirportField id="fly-to" label="To" aside={kind === 'free' ? 'may stay empty' : null} value={to} set={fly.typeTo} note={toSays} problem={same}
          missing={missing('to')} empty={kind === 'free' ? 'Anywhere' : `Type it, or pick one ${narrow ? 'above' : 'on the left'}.`}
          typing={typing.to} write={fly.writeTo} />
      </div>
    );
  }
  const elsewhere = fly.simElsewhere(from);
  const out = !!lacks || (airline && airlineOut);
  if (airline && !fly.listed) {
    const unknown = <><span className="fx-route__ghost" aria-hidden="true">• • • •</span><span className="fx-route__city">comes from your booking</span></>;
    return (
      <div className="fx-route" role="group" aria-label="Route">
        <Apt code={fly.airport?.icao ?? ''} says={fromSays} warn={fly.airport && fly.simElsewhere(fly.airport.icao) && `MSFS is at ${fly.simElsewhere(fly.airport.icao)}`}>{unknown}</Apt><Leg /><Apt code="" to>{unknown}</Apt>
      </div>
    );
  }
  if (airline && !out) {
    const where = narrow ? 'above' : 'on the left';
    const read = at === 'ready' || flights.length > 0;
    return (
      <div className="fx-route fx-route--fields fx-route--flight" role="group" aria-label="Route">
        <Apt code={from} says={from ? fromSays : null} warn={elsewhere && `MSFS is at ${elsewhere}`}>
          <span className="fx-route__city">{fly.openBooking?.listName ? `From ${fly.openBooking.listName}` : read ? 'From: not known' : 'From: once vAMSYS is read'}</span>
        </Apt>
        <Leg dur={dur ?? UNTIMED} />
        <AirportField id="fly-to" label="To" value={to} set={() => fly.dropAirline()} typing={typing.to} write={fly.writeTo} note={toSays}
          missing={missingSlot === 'to'} empty="comes from the flight you pick"
          flights={{
            choices: flightChoices(fly), words: read ? `${flights.length === 1 ? 'One flight matches' : `${flights.length} flights match`}. Pick one ${where}.` : 'The flights are not read yet.',
            none: read ? 'No flight of your airline matches.' : null,
          }} />
      </div>
    );
  }
  return (
    <div className="fx-route" role="group" aria-label="Route">
      <Apt code={from} says={from ? fromSays : null} tag={!!plan} warn={elsewhere && `MSFS is at ${elsewhere}`}>
        <span className="fx-route__city">{airline ? 'From: once vAMSYS is read' : 'No airport yet'}</span>
      </Apt>
      <Leg dur={dur} />
      <Apt code={to} says={toSays} tag={!!plan} to>
        <span className="fx-route__ghost" aria-hidden="true">• • • •</span><span className="fx-route__city">{airline ? 'No flight picked' : 'No airport yet'}</span>
      </Apt>
    </div>
  );
}

/** "Book, plan, file, start, connect." */
const stepWords = (steps: ChainStep[]) => `${steps.map((s, i) => (i ? s.name.toLowerCase() : s.name)).join(', ')}.`;

/** Fly: how you fly on top, what there is to pick from on the left, and the pass with Dispatch on the right. What it does is in useFly.ts. */
interface StartProps extends SetupCalls {
  snapshot: Snapshot; lost: boolean; start: (typed: StartRequest) => Promise<void>; onOpen: (flightId: string) => void;
  plan: (flightId: string, what: PlanPost) => Promise<void>;
  signIn: (site: SessionSite) => Promise<void>; checkSessions: () => Promise<void>; checkPlan: () => Promise<void>; lists: ListCalls;
  draft: StartDraft; change: (next: (now: StartDraft) => StartDraft) => void;
}
/** The form is its own, or the one of the new page it stands in for. */
export function StartScreen(props: StartProps) {
  const held = useContext(HeldFly);
  return held ? <HeldStart {...props} fly={held} /> : <OwnStart {...props} />;
}
// One component each, so that the form reads before the page does.
const OwnStart = (props: StartProps) => useStartPage(props, useFly(props));
const HeldStart = ({ fly, ...props }: StartProps & { fly: Fly }) => useStartPage(props, fly);

function useStartPage({ snapshot, lost, onOpen, plan: planPost, draft, ...calls }: StartProps, fly: Fly) {
  const {
    go, setup, offer, scenario, kind, airline, online, lacks, identity, airlineOut, row, fleet, fleetReads, fleetRefused, fleetEntry, lastFlown, plan, airframe, typed, fields,
    typedType, byPlan, from, to, same, registration, type, callsign, departure, hhmm, chosen, missingSlot, bar, signedOut, disabled, busy, send, sign, wrong,
    open, setOpen, setAirline, setPlanned, setTyped, openAircraft, events, eventAirport, eventsOpen, setEventsOpen, allEvents, setAllEvents,
    served, lists, profiles,
  } = fly;
  const { view } = useSetup(calls);
  const newer = useUpdatePrompt(snapshot);
  const app = useRef<HTMLDivElement>(null);
  const { popups } = usePopups(app, false, false, { pinned: false, hide: () => {} });
  const compact = useNarrow();
  const where = compact ? 'above' : 'on the left';
  const { unsentReport, unsentReportFlight, stillConnected } = snapshot;
  const [notTaken, setNotTaken] = useState<string | null>(null);
  const sent = (flightId: string) => {
    setNotTaken(null);
    planPost(flightId, { type: 'reportSent' }).catch((e: Error) => setNotTaken(e.message));
  };
  const told: BannerText[] = [
    ...[wrong, notTaken].filter((title) => title != null && title !== ''),
    ...(stillConnected ? [`${stillConnected} is still connected: disconnect in vPilot.`] : []),
  ].map((title) => ({ tone: 'needs-you', icon: 'needs-you', title: title!, body: '' }));
  if (unsentReport != null) {
    told.push({
      tone: 'needs-you', icon: 'needs-you', title: `The report${unsentReport && ` for ${unsentReport}`} was not seen as sent. Check Pegasus before you book.`, body: '',
      action: unsentReportFlight ? { label: "It's sent", run: () => sent(unsentReportFlight) } : undefined,
    });
  }
  const banners = [...usePageBanners(told, snapshot, lost), ...newer, ...useCrashLine(snapshot)];

  // What is typed narrows the list, and the page keeps its height meanwhile: where the pass is under the list, it stays in place.
  const picks = useRef<HTMLDivElement>(null);
  const tall = useRef(0);
  const narrowing = !!(fly.typing.from || fly.typing.to);
  const measure = () => { if (!narrowing) tall.current = picks.current?.offsetHeight ?? 0; };

  // Left.
  // The core offers a start exactly while no flight is open.
  const flightOpen = !snapshot.offer;
  const missingAccount = lacks ?? (airline && airlineOut ? 'signedOut' : null);
  const others = ([['planned', setup.simbrief === 'saved'], ['free', true]] as [FlightKind, boolean][]).filter(([k, ready]) => k !== kind && ready);
  const without = (
    <div className="fx-or"><span>Or fly now without it:</span>
      {others.map(([k]) => (
        <button type="button" className="fx-chip" key={k} aria-label={`Fly ${kindName(k)} instead`} onClick={() => fly.pickScenario(scenarioFor(k, fly.netOf(k)))}>{kindName(k)}</button>
      ))}
    </div>
  );
  const gains = ['Dispatch opens your airline’s page for you', 'The plan of your booking, read once it is made', 'Your apps started once it is there'];
  const toAccount = (plugin: string, words: string) => ({ words, go: () => go('settings', { plugin }) });
  const connect = missingAccount && {
    airline: <ConnectCard title="Add your airline's vAMSYS site" line="Add its address in Settings, Plugins. You sign in and book there, in wayPoint's window."
      gains={gains} press={toAccount(SITE.airline, 'Connect vAMSYS')} others={without} />,
    signedOut: <ConnectCard title="Connect vAMSYS to see your airline's flights" line="A window opens to sign in and choose your airline. wayPoint reads your flights after that."
      gains={['Your airport and the flights from it', 'The flight you pick, booked for you', 'Its plan, read once']} press={{ words: 'Connect vAMSYS', go: () => sign(SITE.airline) }} others={without} />,
    planner: <ConnectCard title="Connect SimBrief to plan your route" line="Add your SimBrief name in Settings, Plugins. wayPoint reads your plan with it, when you press."
      gains={['The plan you already made', 'A new plan, filled in for you']} press={toAccount(SITE.planner, 'Connect SimBrief')} others={without} />,
    network: <ConnectCard title="Connect VATSIM to fly online" line="Add your VATSIM ID in Settings, Plugins, or choose Offline above."
      gains={['Your plan filed on VATSIM', 'vPilot connected with your callsign']} press={toAccount(SITE.network, 'Connect VATSIM')} />,
  }[missingAccount];

  // The pass.
  const names = view?.starting?.on ? toolNames(view.starting.tools.filter((t) => t.start).map((t) => t.id)) : '';
  const steps = chainFor(scenario, names || 'Sim and your apps', !!plan, !!fly.setup.simBriefInBrowser);
  const running = busy ? steps.map((s, i) => ({ ...s, state: i === 0 ? 'working' as const : s.state })) : steps;
  const profileSays = profiles.problem ?? (profiles.view?.state !== 'cantRead' ? null : fly.waits.profiles ? ''
    // A reason without a time holds no press back.
    : (profiles.view.limitSeconds == null && profiles.view.limit) || "SimBrief's profiles can't be read now.");
  const minutes = hhmm ? minutesFrom(snapshot.now, hhmm) : null;
  const groups = airline ? fleetGroups(fleet?.aircraft ?? [], offer?.aircraft ?? [], lastFlown) : ownGroups(offer, fly.callsignOf);
  const aircraftType = airline ? fleetEntry?.typeName ?? null : type || null;
  const figures = fleet?.figures;
  const byWords = figures && airline && (figures.passengers || figures.level)
    ? [figures.passengers && `${figures.passengers} pax`, level(figures.level)].filter(Boolean).join(' · ') : 'Load, level, fuel';
  // Asked for and refused: what was said stands there, not the sign.
  const fleetSays = fly.openBooking ? 'Not read while you have an open booking.' : fleetReads ? readingWords('aircraft')
    : fleetRefused ?? (!row || fleet?.at === 'ready' ? null : fleet?.at === 'reading' ? SILENT : fleet?.at === 'limited' ? fly.waits.flights ?? listWords.none! : fleet?.at === 'notInUse' && fly.off ? fly.off : listWords[fleet?.at ?? 'none'] ?? null);
  const head = airline ? (row ? { code: row.callsign ?? 'No callsign listed', line: rowAirline(row, identity) } : fly.listed ? { code: 'Airline flight', line: 'none picked' } : { code: 'vAMSYS flight', line: 'picked in vAMSYS' })
    : kind === 'free' ? { code: 'Free flight', line: 'no plan' }
      : plan ? { code: callsign || 'No callsign', line: "the plan's callsign" }
        : callsign && chosen ? { code: callsign, line: 'your callsign' } : { code: 'Your route', line: `type it here, or pick ${where}` };
  const flownBefore = airline || plan ? null : offer?.flown?.find((r) => r.to === to && r.from === from) ?? null;
  const dur = airline ? durationWords(row?.duration ?? null) : plan ? hoursWords(plan.blockMinutes) : hoursWords(flownBefore?.blockMinutes);
  const target = (slot: string) => (missingSlot === slot && !same ? { 'data-missing': '' } : {});
  const planTag = <span className="fx-tag">plan</span>;
  const sub = fly.out.length > 0 ? `${toolNames(fly.out)} ${fly.out.length > 1 ? 'are' : 'is'} off in Settings, Plugins: that part of the flight is yours.`
    : airline && !fly.listed ? `vAMSYS opens in wayPoint's window. Your apps start once the flight is ${online ? 'booked, planned and filed' : 'booked and planned'}.`
    : airline ? `Your apps start last, once the flight is ${online ? 'booked, planned and filed' : 'booked and planned'}.`
    : kind === 'free' ? 'No plan and no booking. wayPoint starts your apps and tracks the flight.'
      : plan ? `The plan already made is used. Your apps start once it is ${online ? 'filed' : 'read'}.`
        : `${fly.setup.simBriefInBrowser ? 'SimBrief opens in your browser.' : fly.setup.makePlan ? 'wayPoint makes the plan in SimBrief, in its own window.' : 'SimBrief opens in a window of wayPoint\'s: press Generate there.'} Your apps start once the plan is ${online ? 'filed' : 'back'}.`;
  const elsewhere = row && !fly.openBooking ? fly.simElsewhere(from) : null;

  const title = busy ? `Dispatching · 1 of ${steps.length}`
    : missingAccount ? `One thing missing: ${missingAccount === 'planner' ? 'SimBrief' : missingAccount === 'network' ? 'VATSIM' : 'vAMSYS'} is not connected`
      : bar.ready && fly.out.length > 0 ? 'Ready. One press does the rest.'
      : bar.ready ? pressWords(pressed(steps), airline && !fly.listed ? 'book in vAMSYS' : kind === 'planned' && !plan ? (fly.setup.makePlan && !fly.setup.simBriefInBrowser ? null : 'generate in SimBrief') : null) : bar.line;
  const dispatch = (
    <div className="fx-go__actions">
      {!missingAccount && typeof bar.press === 'object' && bar.press && (
        <button type="button" className="wp-button" onClick={() => sign((bar.press as { signIn: SessionSite }).signIn)}>Sign in</button>
      )}
      <button type="button" className="wp-button wp-button--primary fx-dispatch" aria-disabled={disabled} aria-busy={busy || undefined} onClick={() => void send()}>
        {busy ? <><Icon name="loader" />Dispatching</> : <><Icon name="play" />Dispatch</>}
      </button>
    </div>
  );
  const missingLine = () => {
    if (missingAccount === 'network') return compact ? 'Connect it above, or choose Offline.' : 'Connect it on the left, or choose Offline above.';
    if (missingAccount) return `Connect it ${where}, or choose ${others.map(([k]) => kindName(k)).join(' or ')}${compact ? '' : ' above'}.`;
    if (fly.openBooking) return <><button type="button" onClick={fly.openAirline}>Open the booking</button> to fly or cancel it, then read vAMSYS again.</>;
    if (airline && fly.listed && !row) return <>Pick a flight from the list, or type where you <button type="button" onClick={() => focus('fly-to')}>fly to</button>.</>;
    if (missingSlot === 'from' || missingSlot === 'to') {
      return <>Type or pick the airport you <button type="button" onClick={() => focus(`fly-${missingSlot}`)}>{missingSlot === 'to' ? 'fly to' : 'start from'}</button>.</>;
    }
    return null;
  };
  const warns = !busy && !missingAccount && !!elsewhere;
  const subLine = (
    <span className="fx-go__sub" data-warn={warns || undefined}>
      {busy ? 'You can leave this screen.'
        : warns ? `Your aircraft in MSFS is at ${elsewhere}. This flight leaves from ${from}.`
          : !bar.ready || missingAccount ? missingLine() : signedOut ? bar.line : sub}
    </span>
  );

  return (
    <PopupsContext.Provider value={popups}>
      <div className="wp-app" ref={app}>
        <NavRail snapshot={snapshot} page="start" />
        <StartHeader now={snapshot.now} place="fly" line={airline && !fly.listed ? bookLine : flyLines[kind]} update={newer.length ? undefined : snapshot.update} />
        <Banner banners={banners} />
        <main className="wp-app__main">
          <div className="wp-app__content wp-start fx-content">
            <h1 className="wp-visually-hidden" tabIndex={-1}>Fly</h1>
            <ScenarioCards scenario={scenario} netOf={fly.netOf} locked={busy} pick={fly.pickScenario}
              lacking={(k) => (k === 'airline' ? setup.airline !== 'saved' : k === 'planned' && setup.simbrief !== 'saved')}
              hint={busy ? 'Locked while Dispatch runs.' : draft.scenario === null && setup.featured ? 'As on your last flight. One press changes it.' : null}>
              <button type="button" className="wp-button wp-button--sm fx-events" aria-haspopup="dialog" onClick={fly.openEvents}>
                <Icon name="map" />{fly.eventsOn > 0 ? `Events · ${fly.eventsOn}` : 'Events'}
              </button>
            </ScenarioCards>
            <div className="fx-split">
              <div className={busy ? 'fx-split__pick fx-locked' : 'fx-split__pick'} inert={busy || undefined} data-scenario={scenario}
                ref={picks} style={narrowing && tall.current ? { minHeight: tall.current } : undefined}>
                {airline && snapshot.jumpseat && (connect || !fly.listed) && <HereRow fly={fly} snapshot={snapshot} />}
                {connect ?? (airline && !fly.listed ? <AirlineBook fly={fly} /> : airline ? <AirlinePick fly={fly} snapshot={snapshot} /> : <OwnPick fly={fly} snapshot={snapshot} />)}
              </div>

              <section className="fx-pass" aria-label="Your flight">
                <div className="fx-pass__head">
                  <p className="fx-pass__flight"><b>{head.code}</b>{head.line}</p>
                  <span className="fx-tag"><Icon name={kindIcons[kind]} />{kindName(kind)}</span>
                </div>
                <div inert={busy || undefined} onFocusCapture={measure}><Route fly={fly} dur={dur} /></div>

                {kind === 'free' ? <NoneFacts /> : airline && !row ? (
                  <dl className="fx-facts" data-empty="">
                    {(fly.listed ? [['Aircraft', 'From your airline'], ['Departure', 'From the flight'], ['By the airline', 'From the booking']]
                      : [['Aircraft', 'From your booking'], ['Departure', 'From your booking'], ['Network', online ? networkOf(scenario) : 'Offline, nothing filed']]).map(([name, words]) => (
                      <div key={name}><dt>{name}</dt><dd><span className="fx-fact">{words}</span></dd></div>
                    ))}
                  </dl>
                ) : (
                  <dl className="fx-facts">
                    <div>
                      <dt>Aircraft</dt>
                      <dd>
                        {byPlan ? <span className="fx-fact"><span className="fx-mono">{registration}</span> {type} {planTag}</span> : (
                          <button type="button" className="fx-chip" aria-haspopup="dialog" aria-expanded={open === 'aircraft'} aria-controls="fly-aircraft-list"
                            disabled={busy} {...target('aircraft')} onClick={openAircraft}>
                            {registration ? <><span className="fx-mono">{registration}</span> {aircraftType ?? 'type not known'}</> : 'Pick the aircraft'}
                            <Icon name="chevron-down" />
                          </button>
                        )}
                      </dd>
                      {fly.otherAirline && <p className="fx-fact__note" role="status">{fly.otherAirline}</p>}
                      {open === 'aircraft' && !byPlan && (
                        <AircraftList label={`Aircraft for ${airline ? row?.callsign ?? 'this flight' : 'your flight'}`} groups={groups}
                          chosen={registration} reads={fleetReads} says={airline ? fleetSays : null}
                          note={airline ? `The aircraft ${row ? rowAirline(row, identity) : airlineName(identity)} allows on ${row?.callsign ?? 'this flight'}. One pick sets registration and type.`
                            : 'Your sim’s liveries and your SimBrief airframes. One pick sets registration and type.'}
                          pick={(c) => {
                            if (airline) setAirline({ fleet: c.registration });
                            else if (c.airframe) {
                              setPlanned({ airframe: c.airframe, simType: null });
                              setTyped({ pick: null, another: false, registration: null, type: null, anotherType: false });
                            } else {
                              setPlanned({ airframe: null, simType: null });
                              setTyped({ pick: offer?.aircraft.find((a) => a.registration === c.registration) ?? null, another: false, registration: null, type: null, anotherType: false });
                            }
                            if (airline || !(offer?.aircraft.find((a) => a.registration === c.registration)?.typeFrom !== 'found' && !c.airframe)) setOpen(null);
                          }}>
                          {airline && row && !fly.openBooking && !fleetReads && (fleet?.at === 'signedOut' ? (
                            <button type="button" className="wp-button wp-button--sm" onClick={() => sign('vamsys')}>Sign in</button>
                          ) : fleet?.at === 'chooseAirline' || fleet?.at === 'robotCheck' ? (
                            <button type="button" className="wp-button wp-button--sm" onClick={lists.show}>Open the window</button>
                          ) : (fleetRefused || fleet?.at !== 'ready') && !fly.waits.flights && (
                            <button type="button" className="wp-button wp-button--sm" onClick={() => lists.aircraft(row)}>Read again</button>
                          ))}
                          {!airline && (
                            <OwnAircraftExtras fields={fields} type={typedType} airframe={!!airframe} types={offer?.types ?? []}
                              another={() => { setPlanned({ airframe: null, simType: null }); setTyped({ another: true, pick: null, registration: typed.registration ?? '', type: null, anotherType: false }); }}
                              setRegistration={(value) => setTyped({ registration: cleanRegistration(value), type: null, anotherType: false })}
                              setType={(value) => setPlanned({ simType: value })} />
                          )}
                        </AircraftList>
                      )}
                    </div>
                    {kind === 'planned' && !plan && (
                      <div className="fx-facts__wide">
                        <dt>SimBrief profile</dt>
                        <dd>
                          {profiles.view && profiles.view.listed.length + profiles.view.saved.length > 0 ? (
                            <button type="button" className="fx-chip" aria-haspopup="dialog" aria-expanded={open === 'profile'} aria-controls="fly-profile-list"
                              disabled={busy} onClick={() => setOpen(open === 'profile' ? null : 'profile')}>
                              {fly.profileName}<Icon name="chevron-down" />
                            </button>
                          ) : profiles.reading ? <Reading id="profiles" /> : <span className="fx-fact">{fly.profileName}</span>}
                        </dd>
                        {profileSays && <p className="fx-fact__note" role="status">{profileSays}</p>}
                        {profiles.view && (profiles.view.readAt || profiles.again || profiles.rereading) && (
                          <ReadLine readAt={profiles.view.readAt} now={snapshot.now} reads={profiles.rereading && 'profiles'} wait={fly.waits.profiles} name="SimBrief's profiles" again={profiles.again} />
                        )}
                        {open === 'profile' && profiles.view && (
                          <ProfileList view={profiles.view} says={(profiles.view.state === 'cantRead' && fly.waits.profiles) || profileSays || null} chosen={fly.profileId} pick={fly.pickProfile} registration={registration} />
                        )}
                      </div>
                    )}
                    <div>
                      <dt>Departure</dt>
                      <dd>
                        {plan ? <span className="fx-fact"><span className="fx-mono">{plan.departs ? `${hhmm}Z` : 'no time on the plan'}</span> {planTag}</span> : (
                          <button type="button" className="fx-chip" aria-haspopup="dialog" aria-expanded={open === 'departure'} disabled={busy} {...target('departure')}
                            onClick={() => setOpen(open === 'departure' ? null : 'departure')}>
                            <span className="fx-mono">{hhmm ? `${hhmm}Z` : 'not set'}</span>
                            {minutes !== null && <> <small>{inWords(minutes)}</small></>}
                            <Icon name="chevron-down" />
                          </button>
                        )}
                      </dd>
                      {open === 'departure' && !plan && (
                        <div className="fx-acpick fx-acpick--time" role="dialog" aria-label="Departure">
                          <label className="fx-find"><Icon name="clock" />
                            <input id="fly-departure" type="text" value={departure} autoFocus autoComplete="off" aria-label="Departure (UTC)"
                              onChange={(e) => {
                                const said = cleanDeparture(e.target.value);
                                if (airline) setAirline({ departure: said });
                                else setTyped({ departure: said });
                              }}
                              onKeyDown={(e) => { if (e.key === 'Enter' || e.key === 'Escape') setOpen(null); }} />
                            <span className="fx-find__from">UTC</span>
                          </label>
                          <p className="fx-acpick__note">{airline ? (row?.scheduledAt && Date.parse(row.scheduledAt) > Date.parse(snapshot.now) ? "The airline's ETD. Change it if you like." : 'Ten minutes from now. Change it if you like.')
                            : 'Now and 40 minutes. Change it if you like.'}</p>
                        </div>
                      )}
                    </div>
                    {(airline || !plan) && (
                      <div>
                        <dt>{airline ? 'By the airline' : 'By SimBrief'}</dt>
                        <dd>
                          <button type="button" className="fx-chip" aria-expanded={open === 'by'} aria-controls="fly-by" disabled={busy} {...target('by')}
                            onClick={() => setOpen(open === 'by' ? null : 'by')}>
                            {byWords} <Icon name="chevron-down" />
                          </button>
                        </dd>
                      </div>
                    )}
                    {!airline && (
                      <>
                        {plan && <div><dt>Plan</dt><dd><span className="fx-fact">Already made</span></dd></div>}
                        <div><dt>Network</dt><dd><span className="fx-fact">{online ? networkOf(scenario) : 'Offline, nothing filed'}</span></dd></div>
                      </>
                    )}
                  </dl>
                )}
                {open === 'by' && kind !== 'free' && (airline ? row : !plan) && (
                  <div className="fx-by" id="fly-by" role="group" aria-label="The rest of the plan">
                    <dl className="wp-rest__items">
                      {[
                        ['Callsign', airline ? row?.callsign ?? 'No callsign listed' : plan ? plan.callsign ?? 'Not on the plan' : null],
                        ['Passengers', figures?.passengers ?? (airline ? 'By the airline' : 'By SimBrief')],
                        ['Level', level(figures?.level ?? null) ?? 'By SimBrief'],
                        ['Alternate', figures?.alternate ?? 'By SimBrief'],
                        ['Fuel', 'By SimBrief'],
                      ].filter(([, v]) => v !== null).map(([name, value]) => <div key={name}><dt>{name}</dt><dd>{value}</dd></div>)}
                    </dl>
                    {!airline && !plan && (
                      <div className="wp-flow-pick__extra" data-row="callsign">
                        <label htmlFor="fly-callsign"><Icon name="id-card" />Callsign</label>
                        <input className="wp-input" id="fly-callsign" type="text" size={8} value={fields.callsign} maxLength={7} autoComplete="off" spellCheck={false}
                          onChange={(e) => setTyped({ callsign: cleanCallsign(e.target.value) })} />
                        <span className="wp-flow-pick__extra-hint">{online ? 'Optional. Filled into SimBrief and handed over for vPilot. Remembered.' : 'Optional. Filled into SimBrief. Remembered.'}</span>
                      </div>
                    )}
                  </div>
                )}
                {chosen && <PassEvents lines={passLines(from, to, airline ? row?.scheduledAt ?? snapshot.now : snapshot.now, events, online, served)} />}
                <div className="fx-pass__tear" aria-hidden="true" />

                <div className="fx-pass__stub">
                  <Chain steps={running} muted={!!missingAccount || !chosen} />
                  {busy && <div className="fx-bar" style={{ ['--progress' as string]: 0.1 }} aria-hidden="true"><i /></div>}
                  {!compact && (
                    <div className="fx-go">
                      <p className="fx-go__text" role="status"><span className="fx-go__title">{title}</span>{subLine}</p>
                      {dispatch}
                    </div>
                  )}
                </div>
              </section>
            </div>
            <RecentFlights recent={snapshot.recent} onOpen={onOpen} />
            {compact && (
              <div className="fx-strip" role="group" aria-label="Dispatch">
                <p className="fx-go__text" role="status">
                  {bar.ready && !busy && !missingAccount
                    ? <><span className="fx-go__title">{to ? `${from} to ${to}` : from ? `From ${from}` : 'Ready. Next: book in vAMSYS.'}{kind !== 'free' && (to || from) && hhmm ? ` · ${hhmm}Z` : ''}</span>
                      {warns || signedOut ? subLine : <span className="fx-go__sub">{stepWords(steps)}</span>}</>
                    : <><span className="fx-go__title">{title}</span>{subLine}</>}
                </p>
                {dispatch}
              </div>
            )}
          </div>
        </main>
        {eventsOpen && (
          <EventsPanel view={events} failed={fly.eventsFailed || (lost && events?.airline.at === 'reading')} retrying={fly.eventsRetrying} load={fly.eventsAgain} airline={identity?.name ?? null}
            state={events && airlineState({
              view: events, name: identity?.name ?? null, connected: fly.airlineSaved, reads: fly.reads, flightOpen,
              signedIn: fly.vamsysIn, refused: fly.eventsRefused.airline, waits: fly.waits.airline,
            })}
            readable={fly.reads} flightOpen={flightOpen} waits={fly.waits} press={fly.pressEvents}
            networkRefused={fly.eventsRefused.network} networkReading={fly.networkReading} readNetwork={fly.readNetworkEvents}
            served={served} all={allEvents} setAll={setAllEvents} airport={airline ? eventAirport : null} filters={airline} onClose={() => setEventsOpen(false)}
            pickAirport={fly.pickEventAirport && ((code) => {
              fly.pickEventAirport!(code);
              setEventsOpen(false);
            })} />
        )}
      </div>
    </PopupsContext.Provider>
  );
}

/** For an aircraft of the sim: a registration typed by hand, and the SimBrief type when wayPoint can't tell it. */
function OwnAircraftExtras({ fields, type, airframe, types, another, setRegistration, setType }: {
  fields: Fly['fields']; type: string; airframe: boolean; types: string[];
  another: () => void; setRegistration: (value: string) => void; setType: (value: string) => void;
}) {
  const choices = [...new Set([...(type && !types.includes(type) ? [type] : []), ...types])].map((t) => ({ value: t, label: t }));
  return (
    <>
      {!fields.typesRegistration && <button type="button" className="wp-button wp-button--ghost wp-button--sm" onClick={another}>Another aircraft</button>}
      {fields.typesRegistration && (
        <div className="wp-flow-pick__extra" data-row="registration">
          <label htmlFor="fly-reg"><Icon name="id-card" />Registration</label>
          <input className="wp-input" id="fly-reg" type="text" size={10} value={fields.registration} maxLength={10} autoComplete="off" spellCheck={false}
            onChange={(e) => setRegistration(e.target.value)} />
        </div>
      )}
      {!airframe && fields.needsType && (
        <div className="wp-flow-pick__extra" data-row="type">
          <label id="fly-type-l" htmlFor="fly-type"><Icon name="plane" />SimBrief type for {fields.registration}</label>
          <Select id="fly-type" labelId="fly-type-l" choices={choices} placeholder="Pick the type" value={type || null} onPick={setType}
            search={choices.length > 12 ? { label: 'Find a type', none: 'No type matches.', filter: (text) => choices.filter((c) => c.value.includes(text.trim().toUpperCase())) } : undefined} />
        </div>
      )}
    </>
  );
}

/** The airline's level as a flight level when it is only digits; anything else as the site wrote it. */
const level = (text: string | null) => (text && /^\d{2,3}$/.test(text) ? `FL${text.padStart(3, '0')}` : text);
