// The five stops of the first start on one line, drawn as the line of a flight is. A stop that is behind is a way back.
import type { CSSProperties } from 'react';
import { lineSays, stopSays, type Question, type Stop } from '../../stage/first.ts';
import { LineNode } from '../../ui/line/LineNode.tsx';

/** Where the marks stand, in pixels from the top. */
const AT = 22;

export function Stops({ stops, still, onBack }: { stops: readonly Stop[]; still: boolean; onBack: (to: Question) => void }) {
  const x = (i: number) => `${((i + 0.5) / stops.length) * 100}%`, at = stops.findIndex((s) => s.state === 'at');
  return (
    <div className="wl-page-first__stops" data-v="first.steps">
      <svg className="wl-line" role="img" aria-label={lineSays(stops)} style={{ '--wl-line-in': '0%', '--wl-line-out': '0%' } as CSSProperties}>
        {at > 0 && <line className="wl-line__path wl-line__path--flown" x1={x(0)} x2={x(at)} y1={AT} y2={AT} />}
        {at < stops.length - 1 && <line className="wl-line__path wl-line__path--unknown" x1={x(at)} x2={x(stops.length - 1)} y1={AT} y2={AT} />}
        {stops.map((s, i) => (
          <svg className="wl-page-first__stop" key={s.id} x={x(i)}>
            <LineNode stop={{ id: s.id, at: i, icon: s.icon, label: s.name, state: s.state }} last={s.note ?? ''} x={0} y={AT} look="full" wordsX={0} wordY={AT + 34} timeY={AT + 52} />
          </svg>
        ))}
      </svg>
      {stops.map((s, i) => s.to && (
        <button key={s.id} type="button" className="wl-line__press" data-press="first.stop" aria-label={stopSays(s)} disabled={still} style={{ left: x(i), top: AT }} onClick={() => onBack(s.to!)} />
      ))}
    </div>
  );
}
