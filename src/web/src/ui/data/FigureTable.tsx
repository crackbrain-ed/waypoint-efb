import type { ReactNode } from 'react';
import { Icon } from '../base/Icon.tsx';
import { useWidth } from '../lib/width.ts';

export interface FigureCell {
  /** "1.27 G". */
  text: string;
  /** The same, drawn as a number that opens something. */
  drawn?: ReactNode;
  /** A second line: what the figure leaves out. */
  under?: string;
  /** Can't be told, or stands behind the others. */
  quiet?: boolean;
  /** The figure to see first. */
  strong?: boolean;
}
export interface FigureRow {
  id: string;
  name: string;
  /** Beside the name, quiet: "XTWN". */
  beside?: string;
  /** On a line of its own under it. */
  under?: string;
  /** A drawing before the name. */
  mark?: ReactNode;
  /** One for each column after the first. */
  cells: readonly FigureCell[];
}
export interface FigureTableProps {
  /** What is in it, for who can't see it. */
  label: string;
  /** The names of the columns, the first over the names of the rows. */
  head: readonly string[];
  rows: readonly FigureRow[];
  /** So wide the columns need at least. In less room each row stands as its name, with its figures and their names under it. */
  least: number;
  /** A row opens a page of its own by its name. */
  opens?: { press: string; onOpen: (id: string) => void };
}

const Under = ({ text }: { text?: string }) => (text ? <span className="wl-figure-table__under">{text}</span> : null);
const looks = ({ quiet, strong }: FigureCell) => (quiet ? 'quiet' : strong ? 'strong' : undefined);

/** Rows with the same figures each, as columns or on a phone one under the other. */
export function FigureTable({ label, head: [first, ...columns], rows, least, opens }: FigureTableProps) {
  const [place, width] = useWidth<HTMLDivElement>(), narrow = width !== null && width < least;
  const name = ({ id, name: text, beside, under, mark }: FigureRow) => {
    const words = <>{mark}<span className="wl-figure-table__words"><b className="wl-figure-table__name">{text}</b>{beside && <> <span className="wl-figure-table__beside">{beside}</span></>}<Under text={under} /></span></>;
    return opens ? <button type="button" className="wl-figure-table__opens" data-press={opens.press} onClick={() => opens.onOpen(id)}>{words}<Icon name="chevron-right" size={18} /></button> : <div className="wl-figure-table__still">{words}</div>;
  };
  return (
    <div ref={place}>
      {narrow ? (
        <ul className="wl-figure-table" aria-label={label}>
          {rows.map((row) => (
            <li className="wl-figure-table__row" key={row.id}>
              {name(row)}
              <div className="wl-figure-table__cells">{row.cells.map((cell, i) => <span className="wl-figure-table__cell" data-look={looks(cell)} key={columns[i]}><span className="wl-figure-table__under">{columns[i]}</span> {cell.drawn ?? cell.text}<Under text={cell.under} /></span>)}</div>
            </li>
          ))}
        </ul>
      ) : (
        <table className="wl-figure-table" aria-label={label}>
          <thead><tr>{[first, ...columns].map((text) => <th className="wl-figure-table__head" scope="col" key={text}>{text}</th>)}</tr></thead>
          <tbody>{rows.map((row) => <tr className="wl-figure-table__row" key={row.id}><th className="wl-figure-table__first" scope="row">{name(row)}</th>{row.cells.map((cell, i) => <td className="wl-figure-table__cell wl-figure-table__cell--column" data-look={looks(cell)} key={columns[i]}>{cell.drawn ?? cell.text}<Under text={cell.under} /></td>)}</tr>)}</tbody>
        </table>
      )}
    </div>
  );
}
