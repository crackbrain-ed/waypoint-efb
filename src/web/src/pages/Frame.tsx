// The frame around what is shown: the head of a flight, and the page of today inside the new places and head.
import { createContext, useContext, type ReactNode } from 'react';
import { headOf, simOf } from '../stage/head.ts';
import { Icon } from '../ui/base/Icon.tsx';
import { Header, type Out } from '../ui/shell/Header.tsx';
import type { Told } from './registry.ts';
import './today.css';

/** "More", at the end of every head: LineApp gives it, so that no page has to. */
export const HeadMore = createContext<ReactNode>(null);

/** Callsign, route, airline and time. `net` and `outs`: the online state and the ways out, where the stage gives them. */
export function Head({ told, lost, net, outs }: { told: Told; lost: boolean; net?: ReactNode; outs?: Out[] }) {
  const { callsign, from, to, free, meta, clock } = headOf(told);
  const route = from && to ? <><b>{from}</b> to <b>{to}</b></> : from ? <b>{from}</b> : free;
  return <Header callsign={callsign ?? undefined} route={route} meta={meta || undefined} clock={clock} old={lost} net={net} outs={outs} more={useContext(HeadMore) ?? undefined} />;
}

/** The sim and what it does. The page of today has it in its rail, which is not drawn in the new frame. */
export function Sim({ told }: { told: Told }) {
  const { name, state, icon } = simOf(told);
  return <div className="wl-page-around__sim" data-v="sim.state">{icon && <Icon name={icon} size={18} />}<span>{name}</span> <span className="wl-page-around__sim-state">{state}</span></div>;
}

/** The way back to the new page, where that page has opened the page of today itself. */
export const BackContext = createContext<ReactNode>(null);

/** The page of today keeps its own styles, so it stands beside the parts of the new frame and never in them. */
export function Today({ nav, head, sim, children }: { nav: ReactNode; head: ReactNode; sim?: ReactNode; children: ReactNode }) {
  const back = useContext(BackContext);
  return (
    <div className="wl-page-around">
      <div className="wl-root wl-page-around__nav">{nav}{sim}</div>
      <div className="wl-root wl-page-around__head">{head}{back && <div className="wl-page-around__back">{back}</div>}</div>
      <div className="wl-page-around__today">{children}</div>
    </div>
  );
}
