import type { KeyboardEvent } from 'react';

const FORWARD = ['ArrowRight', 'ArrowDown'], BACK = ['ArrowLeft', 'ArrowUp'];

/** An arrow, Home or End on one of a row of things moves the focus along the row, past the end to the start. Gives where it went. */
export function along(e: KeyboardEvent<HTMLElement>, all: string): HTMLElement | undefined {
  const back = BACK.includes(e.key) || e.key === 'End';
  if (!back && !FORWARD.includes(e.key) && e.key !== 'Home') return;
  const here = e.target as HTMLElement, row = [...e.currentTarget.querySelectorAll<HTMLElement>(all)].filter((one) => !one.matches(':disabled'));
  if (!row.includes(here)) return;
  e.preventDefault();
  if (back) row.reverse();
  // From here on in that direction; Home and End begin at the end of the row.
  const further = e.key.startsWith('Arrow') && row.find((one) => here.compareDocumentPosition(one) & (back ? 2 : 4));
  const to = further || row[0];
  to?.focus();
  return to;
}
