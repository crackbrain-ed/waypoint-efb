// The new look: the frame with its places, the page registered for where the pilot is, and the parts around every page. A place without a
// page of its own has the page of today in the new frame.
import { useEffect, useLayoutEffect, useRef, useState, type ComponentType, type ReactNode, type RefObject } from 'react';
import type { OwnPage, PageId } from '../page.ts';
import type { LastPlace } from '../stage/values.ts';
import { NavRail } from '../ui/shell/NavRail.tsx';
import type { Actions } from '../wire/actions.ts';
import { placeOf } from '../wire/place.ts';
import { Head, Sim, Today } from './Frame.tsx';
import { around, entryFor, placeFor, places, type PageProps, type Part, type PlaceId, type Told } from './registry.ts';

type Load = Part<never>['load'];
const loaded = new Map<Load, ComponentType<never>>();

/** A part whose code comes when it is first shown. Until then `waiting`; `instead` where it did not come. */
function Loaded<Props extends object>({ load, props, waiting = null, instead = null }: { load: Part<Props>['load']; props: Props; waiting?: ReactNode; instead?: ReactNode }) {
  const [, seen] = useState(0), [failed, setFailed] = useState<Load | null>(null), key = load as Load;
  useEffect(() => {
    if (loaded.has(key)) return;
    let gone = false;
    load().then((m) => { loaded.set(key, m.default as ComponentType<never>); if (!gone) seen((n) => n + 1); }, () => { if (!gone) setFailed(() => key); });
    return () => { gone = true; };
  }, [load, key]);
  const Draw = loaded.get(key) as ComponentType<Props> | undefined;
  return Draw ? <Draw {...props} /> : failed === key ? instead : waiting;
}

/** Windows' own setting. */
const windowsStill = () => window.matchMedia?.('(prefers-reduced-motion: reduce)').matches ?? false;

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
  /** The page of today for this place. */
  children: ReactNode;
}

export function LineApp({ told, lost, lock, page, fromLogbook, go, actions, still: asked, last, children }: LineAppProps) {
  const entry = entryFor(page), still = asked || __TABLET__ || windowsStill();
  useLayoutEffect(() => {
    const root = document.documentElement;
    if (still) root.setAttribute('data-wl-motion', 'still');
    else root.removeAttribute('data-wl-motion');
  }, [still]);
  // What was refused on another page is over.
  const shown = useRef(page);
  useEffect(() => {
    if (shown.current !== page) actions.leave();
    shown.current = page;
  }, [page, actions]);

  // Before the core has told anything, and in the first steps, there is no other place to go to.
  const pick = told && page !== 'firstRun' ? (id: string) => go(id === 'fly' ? null : id as Exclude<PlaceId, 'fly'>) : undefined;
  const nav = <NavRail places={places} value={placeFor(page, fromLogbook, entry)} onPick={pick} press="nav.place" label="Places" mark="wayPoint" />;
  const inFrame = (what: ReactNode) => <Today nav={nav} head={told && <Head told={told} lost={lost} />} sim={told && <Sim told={told} />}>{what}</Today>;
  if (!told) return inFrame(children);
  const common = { told, lost, place: placeOf(lock), actions, still };
  const props: PageProps = { ...common, nav, last, today: inFrame(children) };
  return (
    <>
      {entry ? <Loaded load={entry.load} props={props} waiting={inFrame(null)} instead={props.today} /> : props.today}
      {around.map(({ id, load }) => <Loaded key={id} load={load} props={common} />)}
    </>
  );
}
