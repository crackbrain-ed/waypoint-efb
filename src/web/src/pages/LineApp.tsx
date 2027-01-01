// The page: the frame with its places, the page registered for where the pilot is, and the parts around every page.
import { useContext, useEffect, useLayoutEffect, useRef, useState, type ComponentType, type ReactNode, type RefObject } from 'react';
import { DebriefContext } from '../debriefPage.ts';
import { FormFlowContext } from '../flowView.ts';
import { screenStage } from '../flightScreen.ts';
import type { OwnPage, PageId } from '../page.ts';
import { LONGEST } from '../startPicture.ts';
import { flightOf, ownEnded } from '../stage/debrief/flight.ts';
import { CANT_SHOW } from '../stage/sentence.ts';
import { ToastContext } from '../useToast.ts';
import type { Ending } from '../stage/dialogs.ts';
import type { LastPlace } from '../stage/values.ts';
import { useStep } from '../ui/lib/moves.ts';
import { Toast } from '../ui/overlay/Toast.tsx';
import { Banner } from '../ui/shell/Banner.tsx';
import { inStep, LADDER, ladder, lineClock } from '../ui/line/lineClock.ts';
import { Ground } from '../ui/shell/AppShell.tsx';
import { NavRail } from '../ui/shell/NavRail.tsx';
import type { ScenarioId } from '../viewModel.ts';
import type { Actions } from '../wire/actions.ts';
import { placeOf } from '../wire/place.ts';
import { useFront } from './fly/front.ts';
import { useMoreEntry } from './fly/More.tsx';
import { useSign } from './fly/Sign.tsx';
import { interrupted } from '../stage/interrupted.ts';
import { Lines, SettingsLine } from './around/Lines.tsx';
import { NoAnswer } from './around/NoAnswer.tsx';
import { NoPage } from './around/NoPage.tsx';
import { Behind, type Pictures } from './Behind.tsx';
import { Head, HeadLines, HeadMore, HeadSign, Lost, Sim, Waits } from './Frame.tsx';
import { PageSky } from './PageSky.tsx';
import { Safe } from './Safe.tsx';
import { around, entryFor, placeFor, places, type Over, type PageEntry, type PageProps, type Part, type PlaceId, type Told } from './registry.ts';

type Load = Part<never>['load'];
const loaded = new Map<Load, ComponentType<never>>();

/** A part whose code comes when it is first shown. Until then `waiting`; `instead` where it did not come, or is not there after as long as the start picture stands at most. `onDrawn`: it stands, or the words in its place. */
function Loaded<Props extends object>({ load, props, waiting = null, instead, onDrawn }: { load: Part<Props>['load']; props: Props; waiting?: ReactNode; instead?: (why: 'failed' | 'late') => ReactNode; onDrawn?: () => void }) {
  const [, seen] = useState(0), [without, setWithout] = useState<{ key: Load; why: 'failed' | 'late' } | null>(null), key = load as Load;
  useEffect(() => {
    if (loaded.has(key)) return;
    let gone = false;
    const late = window.setTimeout(() => setWithout({ key, why: 'late' }), LONGEST);
    load().then((m) => { loaded.set(key, m.default as ComponentType<never>); if (!gone) seen((n) => n + 1); }, () => { if (!gone) setWithout({ key, why: 'failed' }); }).finally(() => window.clearTimeout(late));
    return () => { gone = true; window.clearTimeout(late); };
  }, [load, key]);
  const Draw = loaded.get(key) as ComponentType<Props> | undefined;
  const why = without?.key === key ? without.why : null, stands = !!Draw || why !== null;
  useEffect(() => { if (stands) onDrawn?.(); }, [stands]);
  return Draw ? <Draw {...props} /> : why ? instead?.(why) ?? null : waiting;
}

/** A flight that was interrupted has this page until the pilot has answered and it goes on. No address shows it, so no file registers it. */
const resume: PageEntry = { id: 'resume', shows: [], rail: 'fly', load: () => import('./resume/Resume.tsx') };

/** Windows' own setting. */
const windowsStill = () => window.matchMedia?.('(prefers-reduced-motion: reduce)').matches ?? false;

/** What of the ladder a style makes stand, by what is on the root: first what moves at work, then the figures too. */
const mark = (step: number) => (step > LADDER.indexOf('digits') ? 'plain' : step > LADDER.indexOf('activity') ? 'quiet' : null);

export interface LineAppProps {
  told: Told | null;
  lost: boolean;
  lock: Parameters<typeof placeOf>[0];
  page: PageId;
  /** The debrief that is open was opened in the Logbook. */
  fromLogbook: boolean;
  /** Null is Fly. */
  go: (to: OwnPage | null) => void;
  actions: Actions;
  still: boolean;
  /** It outlives a lock, which takes this whole part away. */
  last: RefObject<LastPlace | null>;
  over: Omit<Over, 'ending' | 'onEnding'>;
  /** The pilot's own pictures, for what is behind the page. */
  pictures: Pictures;
  /** The version of the setup now, for a press that changes it. */
  setupVersion: () => Promise<string>;
  /** The page itself is drawn, and no longer the frame alone. */
  onPage?: () => void;
}

/** Stands where a part fell, and tells the page so: what is read out stood there empty before. */
function Fallen({ tell, children }: { tell: (there: boolean) => void; children?: ReactNode }) {
  useEffect(() => { tell(true); return () => tell(false); }, [tell]);
  return children;
}

/** Without the places where the fault is in what stands around a page. */
export const LineApp = (props: LineAppProps) => <Safe part="frame" on={props.page} instead={<NoPage why="fault" place={placeOf(props.lock)} nav={null} head={null} />}><Framed {...props} /></Safe>;

function Framed({ told, lost, lock, page: at, fromLogbook, go, actions, still: asked, last, over, pictures, setupVersion, onPage }: LineAppProps) {
  // The debrief of the flight that has just ended, opened by wayPoint after a restart or from a notification, is the one on Fly: with its report and the ways on.
  const opened = useContext(DebriefContext)?.id, page: PageId = at === 'debrief' && !fromLogbook && told && opened && ownEnded(told) === opened ? 'flight' : at;
  const entry = page === 'flight' && told && interrupted(told) ? resume : entryFor(page), still = asked || __TABLET__ || windowsStill(), step = useStep(), moves = still ? 'still' : mark(step);
  useLayoutEffect(() => {
    const root = document.documentElement;
    if (moves) root.setAttribute('data-wl-motion', moves);
    else root.removeAttribute('data-wl-motion');
  }, [moves]);
  // It goes back up with another flight, or by the pilot's press on Movement.
  const flight = told && flightOf(told), of = useRef({ flight, asked });
  useEffect(() => {
    const was = of.current;
    of.current = { flight: flight ?? was.flight, asked };
    if ((flight !== null && was.flight !== null && flight !== was.flight) || (was.asked && !asked)) ladder.reset();
  }, [flight, asked]);
  useEffect(() => { inStep(); lineClock.look(); }, [told]);
  useEffect(() => {
    const starts = ['animationstart', 'transitionstart'];
    for (const s of starts) document.addEventListener(s, inStep);
    return () => { for (const s of starts) document.removeEventListener(s, inStep); };
  }, []);
  // What was refused on another page is over.
  const shown = useRef(page);
  useEffect(() => {
    if (shown.current !== page) actions.leave();
    shown.current = page;
  }, [page, actions]);

  // What lies over a page has no place in it: that it fell is said over the page as well.
  const [noneOver, setNoneOver] = useState(false), [noLines, setNoLines] = useState(false);
  const [ending, setEnding] = useState<Ending | null>(null), tell = useContext(ToastContext);
  const onEnding = (next: Ending | null) => {
    if (next?.kind !== 'tonight') return setEnding(next);
    void actions.press('more.tonight', { flight: next.flight }).then((went) => { if (went.end === 'refused') tell({ title: went.says, body: went.fix ?? '', icon: 'needs-you' }); });
  };
  const front = useFront(told), [formFlow, setFormFlow] = useState<ScenarioId | null>(null);
  const more = useMoreEntry({ front, onBring: (ask) => { front.bring(ask); go(null); }, told: page === 'firstRun' ? null : told, lost, place: placeOf(lock), pinSet: !!lock?.pinSet, actions, onFlows: () => go('flows'), onEnding, setupVersion });

  const sign = useSign(page === 'firstRun' ? null : told, lost, page !== 'flight', actions);

  // Before the core has told anything, and in the first steps, there is no other place to go to.
  const pick = told && page !== 'firstRun' ? (id: string) => go(id === 'fly' ? null : id as Exclude<PlaceId, 'fly'>) : undefined;
  const nav = <NavRail places={places} value={placeFor(page, fromLogbook, entry)} onPick={pick} press="nav.place" label="Places" mark="wayPoint" more={more?.bar} />;
  const waits = <Waits nav={nav} head={told && <><SettingsLine told={told} lost={lost} place={placeOf(lock)} page={page} /><Head told={told} lost={lost} /></>} sim={told && <Sim told={told} />} />;
  if (!told) return lost ? <NoAnswer place={placeOf(lock)} /> : waits;
  const common = { told, lost, place: placeOf(lock), actions, still };
  const without = (why: 'failed' | 'late' | 'fault') => <NoPage why={why} place={common.place} nav={nav} head={<Head told={told} lost={lost} />} />;
  const props: PageProps = { ...common, nav, last, front, onEnding, instead: without('failed') };
  return (
    <Behind told={told} lost={lost} pictures={pictures}><Ground.Provider value={<Safe part="sky" instead={null}><PageSky told={told} last={last} /></Safe>}><Lost.Provider value={lost}><HeadSign.Provider value={sign.head}><HeadMore.Provider value={more?.button}><HeadLines.Provider value={<Safe part="lines" on={page} instead={<Fallen tell={setNoLines}><Banner tone="caution" icon="failed" wire="page.part" text={CANT_SHOW.part} /></Fallen>}><Lines told={told} lost={lost} place={common.place} page={page} scenario={formFlow} actions={actions} /></Safe>}>
      {/* First: after the page, which is as high as the window, its one pixel would make the window scroll. */}
      <p className="wl-said" role="alert" aria-live="assertive">{noLines ? CANT_SHOW.part : ''}</p>
      <FormFlowContext.Provider value={setFormFlow}><Safe part={`page.${entry.id}`} on={`${page} ${flight} ${screenStage(told)}`} instead={without('fault')}><Loaded load={entry.load} props={props} waiting={waits} instead={without} onDrawn={onPage} /></Safe></FormFlowContext.Provider>
      {around.map(({ id, load }) => <Safe part={`around.${id}`} on={page} instead={<Fallen tell={setNoneOver} />} key={id}><Loaded load={load} props={{ ...common, over: { ...over, ending, onEnding } }} /></Safe>)}
      <Toast text={noneOver ? CANT_SHOW.part : null} icon="failed" close="Dismiss" onDismiss={() => setNoneOver(false)} />
      {more?.panel}{sign.panel}
    </HeadLines.Provider></HeadMore.Provider></HeadSign.Provider></Lost.Provider></Ground.Provider></Behind>
  );
}
