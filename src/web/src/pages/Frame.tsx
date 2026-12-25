// The frame around what is shown: the head of a flight, and the page of today inside the new places and head.
import { createContext, useContext, useRef, useState, type ReactNode } from 'react';
import { headOf, simOf } from '../stage/head.ts';
import { nowOf } from '../stage/model.ts';
import { Icon } from '../ui/base/Icon.tsx';
import { MoreList } from '../ui/base/MoreList.tsx';
import { Popover } from '../ui/overlay/Popover.tsx';
import { Header, type Out } from '../ui/shell/Header.tsx';
import { yourTime, zoneHere } from '../wire/format.local.ts';
import type { Told } from './registry.ts';
import './today.css';

/** "More", at the end of every head: LineApp gives it, so that no page has to. */
export const HeadMore = createContext<ReactNode>(null);

/** The lines about wayPoint itself, over every head: LineApp gives them. A page of today has its own, so there they are left out. */
export const HeadLines = createContext<ReactNode>(null);

/** Behind the clock: this device's own time, the date and the offset. Only here; an airport's time never uses this zone. */
function useYourTime(now: string, lost: boolean) {
  const [open, setOpen] = useState(false), opener = useRef<HTMLElement>(null), { time, date, offset } = yourTime(now, zoneHere()), wire = 'head.local';
  return {
    press: { press: 'head.time', name: 'your time', open, onPress: (from: HTMLElement) => { opener.current = from; setOpen(true); } },
    list: (
      <Popover anchor={opener} open={open} onClose={() => setOpen(false)} title="Your time" heading close="Close" narrow>
        <MoreList rows={[{ wire, label: 'Local time', text: time, ...(lost && { tag: 'old' }) }, { wire, label: 'Date', text: date }, { wire, label: 'Offset', text: offset }]} />
      </Popover>
    ),
  };
}

/** Callsign, route, airline and time. `net` and `outs`: the online state and the ways out, where the stage gives them. */
export function Head({ told, lost, net, outs }: { told: Told; lost: boolean; net?: ReactNode; outs?: Out[] }) {
  const { callsign, from, to, free, meta, clock } = headOf(told), yours = useYourTime(nowOf(told), lost);
  const route = from && to ? <><b>{from}</b> to <b>{to}</b></> : from ? <b>{from}</b> : free;
  return (
    <>
      {useContext(HeadLines)}
      <Header callsign={callsign ?? undefined} route={route} meta={meta || undefined} clock={clock} clockMore={yours.press} old={lost} net={net} outs={outs} more={useContext(HeadMore) ?? undefined} />
      {yours.list}
    </>
  );
}

/** The page has lost the core. LineApp says it once for all that stands around a page. */
export const Lost = createContext(false);

/** The sim and what it does. The page of today has it in its rail, which is not drawn in the new frame. Without the core it is what was so last. */
export function Sim({ told }: { told: Told }) {
  const { name, state, icon: now } = simOf(told), lost = useContext(Lost), icon = lost ? 'stale' : now;
  return <div className="wl-page-around__sim" data-v="sim.state" data-state={lost ? 'stale' : undefined}>{icon && <Icon name={icon} size={18} />}<span>{name}</span> <span className="wl-page-around__sim-state">{state}</span></div>;
}

/** The way back to the new page, where that page has opened the page of today itself. */
export const BackContext = createContext<ReactNode>(null);

/** The page of today keeps its own styles, so it stands beside the parts of the new frame and never in them. */
export function Today({ nav, head, sim, children }: { nav: ReactNode; head: ReactNode; sim?: ReactNode; children: ReactNode }) {
  const back = useContext(BackContext);
  return (
    <HeadLines.Provider value={null}>
    <div className="wl-page-around">
      <div className="wl-root wl-page-around__nav">{nav}{sim}</div>
      <div className="wl-root wl-page-around__head">{head}{back && <div className="wl-page-around__back">{back}</div>}</div>
      <div className="wl-page-around__today">{children}</div>
    </div>
    </HeadLines.Provider>
  );
}
