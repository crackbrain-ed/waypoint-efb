// A table of flights on the page of a question: the newest first, and all of them by a press. A flight opens its page.
import { useRef } from 'react';
import { FigureTable, type FigureTableProps } from '../../ui/data/FigureTable.tsx';
import { All } from './Airports.tsx';
import type { TabProps } from './tab.ts';
import { useKept } from './useKept.ts';

/** So many stand there first. */
export const FIRST = 10;
export function Shown({ rows, wire, down, ...table }: Omit<FigureTableProps, 'opens'> & { wire: 'ins.told' | 'ins.route' } & Pick<TabProps, 'down'>) {
  const [all, setAll] = useKept(`${wire}.all`, false), list = useRef<HTMLDivElement>(null);
  return (
    <>
      <div ref={list} tabIndex={-1} data-v={`${wire}.flights`}><FigureTable {...table} rows={all ? rows : rows.slice(0, FIRST)} opens={{ press: `${wire}.open`, onOpen: (id) => down({ tab: 'logbook', flight: id }) }} /></div>
      {!all && rows.length > FIRST && <All press={`${wire}.all`} list={list} onAll={() => setAll(true)} />}
    </>
  );
}
