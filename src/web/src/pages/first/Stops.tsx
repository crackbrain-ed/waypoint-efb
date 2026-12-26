// The five stops of the first start on one line, drawn as the line of a flight is. A stop that is behind is a way back.
import type { CSSProperties } from 'react';
import { lineSays, stopSays, type Question, type Stop } from '../../stage/first.ts';
import { evenly } from '../../ui/line/geometry.ts';
import { LineNode } from '../../ui/line/LineNode.tsx';

/** Where the marks stand, in pixels from the top. */
const AT = 22;

export function Stops({ stops, still, onBack }: { stops: readonly Stop[]; still: boolean; onBack: (to: Question) => void }) {
  const place = (i: number) => evenly(i, stops.length), x = (i: number) => `${place(i).share * 100}%`, at = stops.findIndex((s) => s.state === 'at');
  // The path ends inside the first and the last ring.
  return (
    <div className="wl-page-first__stops" data-v="first.steps">
      <svg className="wl-line" role="img" aria-label={lineSays(stops)} style={{ '--wl-line-in': '0%', '--wl-line-out': '0%' } as CSSProperties}>
        {at > 0 && <line className="wl-line__path wl-line__path--flown" x1="2%" x2={x(at)} y1={AT} y2={AT} />}
        {at < stops.length - 1 && <line className="wl-line__path wl-line__path--unknown" x1={x(at)} x2="98%" y1={AT} y2={AT} />}
        {stops.map((s, i) => (
          <svg className="wl-page-first__stop" key={s.id} x={x(i)}>
            <LineNode stop={{ id: s.id, at: i, icon: s.icon, label: s.name, state: s.state }} last={s.note ?? ''} x={place(i).by} y={AT} look="full" wordsX={i % (stops.length - 1) ? place(i).by : 0} words={i === 0 ? 'start' : i === stops.length - 1 ? 'end' : undefined} wordY={AT + 34} timeY={AT + 52} />
          </svg>
        ))}
      </svg>
      {stops.map((s, i) => s.to && (
        <button key={s.id} type="button" className="wl-line__press" data-press="first.stop" aria-label={stopSays(s)} disabled={still} style={{ left: `calc(${x(i)} + ${place(i).by}px)`, top: AT }} onClick={() => onBack(s.to!)} />
      ))}
    </div>
  );
}
