// How many rows of an action's small steps the shell holds between the line and the weather. The numbers belong to the
// bands of app-shell.css and are held against the drawn page by the scene AppShell; nobody measures the screen for them.

/** The check sizes by their width, as the styles tell them apart, each with its height and its rows. */
const SIZES = [
  { upTo: 700, height: 844, rows: 6 },
  { upTo: 900, height: 1280, rows: 16 },
  { upTo: 1160, height: 768, rows: 6 },
  { upTo: Infinity, height: 800, rows: 7 },
];
/** One step in one line: its words and the space under them. */
export const STEP_ROW = 28;

/** The rows in a window of this size: those of its check size, fewer where the window is lower, never none. */
export function stepRows(width: number, height: number): number {
  const size = SIZES.find((s) => width <= s.upTo)!;
  return Math.max(1, size.rows - Math.ceil(Math.max(0, size.height - height) / STEP_ROW));
}
