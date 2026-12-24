// The frame around what is shown: the head of a flight, and the page of today inside the new places and head.
import type { ReactNode } from 'react';
import { headOf } from '../stage/head.ts';
import { Header } from '../ui/shell/Header.tsx';
import type { Told } from './registry.ts';
import './today.css';

/** Callsign, route, airline and time. `net`: the online state, where the stage gives one. */
export function Head({ told, lost, net }: { told: Told; lost: boolean; net?: ReactNode }) {
  const { callsign, from, to, free, meta, clock } = headOf(told);
  const route = from && to ? <><b>{from}</b> to <b>{to}</b></> : from ? <b>{from}</b> : free;
  return <Header callsign={callsign ?? undefined} route={route} meta={meta || undefined} clock={clock} old={lost} net={net} />;
}

/** The page of today keeps its own styles, so it stands beside the parts of the new frame and never in them. */
export function Today({ nav, head, children }: { nav: ReactNode; head: ReactNode; children: ReactNode }) {
  return (
    <div className="wl-page-around">
      <div className="wl-root wl-page-around__nav">{nav}</div>
      <div className="wl-root wl-page-around__head">{head}</div>
      <div className="wl-page-around__today">{children}</div>
    </div>
  );
}
