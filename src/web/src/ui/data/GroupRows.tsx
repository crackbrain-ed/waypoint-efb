import type { ReactNode } from 'react';
import { ChartKey } from './Chart.tsx';

export interface GroupRow {
  id: string;
  /** "To XEXA". */
  name: string;
  /** Under it: "73 flights". */
  count: ReactNode;
  /** "1.27 G", or in place of it why there is none. */
  figure: string;
  quiet?: boolean;
  /** A part of all as a bar, or each value as a tick with the middle of them. Neither: nothing is drawn. */
  share?: { count: number; of: number };
  values?: { each: readonly number[]; middle: number | null; /** The ticks in words, for who can't see them. */ said: string };
}
export interface GroupRowsProps {
  rows: readonly GroupRow[];
  /** Under the ticks. Null: no row has a middle. */
  signs?: { each: string; middle: string | null };
}

/** The ticks keep off the ends by so many percent. */
const AIR = 1;
const Tick = ({ kind, at, half }: { kind: 'each' | 'middle'; at: string; half: number }) => <line className={`wl-group-rows__${kind}`} x1={at} x2={at} y1={12 - half} y2={12 + half} />;

function Drawn({ share, values, low, high }: Pick<GroupRow, 'share' | 'values'> & { low: number; high: number }) {
  const at = (v: number) => `${+(high > low ? AIR + ((v - low) / (high - low)) * (100 - 2 * AIR) : 50).toFixed(2)}%`;
  return (
    <svg className="wl-group-rows__drawing" aria-hidden="true">
      {share && <><rect className="wl-group-rows__all" y="8" width="100%" height="8" /><rect className="wl-group-rows__part" y="8" width={`${share.of > 0 ? +(Math.min(1, share.count / share.of) * 100).toFixed(2) : 0}%`} height="8" /></>}
      {values && <><line className="wl-group-rows__range" x1="0" x2="100%" y1="12" y2="12" />{[...new Set(values.each)].map((v) => <Tick kind="each" at={at(v)} half={6} key={v} />)}{values.middle !== null && <Tick kind="middle" at={at(values.middle)} half={11} />}</>}
    </svg>
  );
}

/** Groups under each other, each with its count and its value on one scale for all rows. No row is drawn stronger than another. */
export function GroupRows({ rows, signs }: GroupRowsProps) {
  const all = rows.flatMap((r) => r.values?.each ?? []), low = Math.min(...all), high = Math.max(...all);
  return (
    <div>
      <ul>
        {rows.map(({ id, name, count, figure, quiet, share, values }) => (
          <li className="wl-group-rows" data-group={id} tabIndex={-1} key={id}>
            <span><span className="wl-group-rows__name">{name}</span>{' '}<span className="wl-group-rows__count">{count}</span></span>{' '}
            <span className="wl-group-rows__place">{(share || values) && <Drawn share={share} values={values} low={low} high={high} />}{values && <span className="wl-said">{values.said} </span>}</span>
            <span className="wl-group-rows__figure" data-quiet={quiet || undefined}>{figure}</span>
          </li>
        ))}
      </ul>
      {signs && <ChartKey signs={[{ kind: { drawn: <path className="wl-group-rows__each" d="M12 2V14" />, air: 10 }, text: signs.each }, ...(signs.middle ? [{ kind: { drawn: <path className="wl-group-rows__middle" d="M12 0V16" />, air: 10 }, text: signs.middle }] : [])]} />}
    </div>
  );
}
