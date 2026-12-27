// The numbers of the Logbook that open their flights: in a sentence, in a table, as a figure and under a drawing.
import { createContext, useContext } from 'react';
import type { Shown, Way } from '../../stage/insights/ways.ts';
import { Button } from '../../ui/base/Button.tsx';
import { Doors } from '../../ui/base/Door.tsx';

/** Opens the flights of a set, and keeps the number that was pressed. */
export const WayContext = createContext<(set: string, n: number) => void>(() => {});

export function Ways({ text, ways }: { text: string; ways?: readonly Way[] }) {
  const open = useContext(WayContext);
  return <Doors text={text} ways={ways} press="fs.open" onOpen={({ set, n }) => open(set, n)} />;
}

/** The rows of a table with the numbers of its cells that open their flights. */
export const withWays = <Cell extends { text: string; ways?: readonly Way[] }, Row extends { cells: readonly Cell[] }>(rows: readonly Row[]) =>
  rows.map((row) => ({ ...row, cells: row.cells.map(({ ways, ...cell }) => ({ ...cell, ...(ways?.length && { drawn: <Ways text={cell.text} ways={ways} /> }) })) }));

/** For a figure of its own. */
export const drawnWays = (text: string | undefined, ways: readonly Way[] = []) => (text && ways.length ? { drawn: <Ways text={text} ways={ways} /> } : {});

/** Under a drawing, for what is chosen there. */
export function ShowWays({ ways = [] }: { ways?: readonly Shown[] }) {
  const open = useContext(WayContext);
  return ways.map(({ text, name, n, set }) => <Button kind="link" beside press="fs.open" name={name} onPress={() => open(set, n)} key={set}>{text}</Button>);
}
