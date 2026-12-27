import { Icon } from '../../base/Icon.tsx';
import { FigureTable, type FigureTableProps } from '../../data/FigureTable.tsx';
import { TABLE } from '../recorded.ts';
import { State } from '../State.tsx';

const DRAWN: Record<string, [name: string, table: FigureTableProps]> = {
  still: ['figures alone, one missing', TABLE],
  opens: ['with a drawing, a line under the name and a page of its own', { ...TABLE, rows: TABLE.rows.map((r) => ({ ...r, mark: <Icon name="logbook" />, under: 'Hard from 2.2 G' })), opens: { press: 'example', onOpen: () => {} } }],
  long: ['a long name', { ...TABLE, rows: [{ ...TABLE.rows[0], name: 'Example Twinjet Long Range with a name that goes on' }] }],
};
export const views = Object.keys(DRAWN);
export const kept: [number, number][] = [[1392, 814], [390, 844]];

export default function Scene({ view = 'still' }: { view?: string }) {
  const [name, table] = DRAWN[view];
  return <div style={{ maxWidth: 1160, padding: '16px 24px' }}><State name={name}><div style={{ width: '100%' }}><FigureTable {...table} /></div></State></div>;
}

/** No figure reaches out of its table, and a phone has the list. */
export function check(): string[] {
  const table = document.querySelector('.wl-figure-table')!, edge = table.parentElement!.getBoundingClientRect().right;
  const out = [...table.querySelectorAll('.wl-figure-table__cell, .wl-figure-table__name')].filter((cell) => cell.getBoundingClientRect().right > edge + 1).map((cell) => `"${cell.textContent}" reaches out`);
  return (table.tagName === 'TABLE') === innerWidth > 700 ? out : [...out, 'not the form of this width'];
}
