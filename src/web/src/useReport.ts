import { createContext } from 'react';
import type { ReportFact, ReportKind, ReportTyped } from './report.ts';

export interface ReportCalls {
  /** What wayPoint adds, read anew each time. `last` is about the run before this one. */
  facts: (kind: ReportKind, last: boolean) => Promise<ReportFact[]>;
  /** The pilot answered the line about a crash. */
  crashSeen: () => Promise<unknown>;
}

/** What was typed and taken out, and whether it is about the run before: kept while the sheet is closed, in memory only, and never sent by itself. */
export interface ReportDraft extends ReportTyped { removed: string[]; last: boolean }
export const noDraft: ReportDraft = { title: '', what: '', did: '', removed: [], last: false };

/** Opens the report's sheet, over whatever page is open; held by `App.tsx`. */
export const ReportContext = createContext<{ open: (kind: ReportKind, last?: boolean) => void; crashSeen: ReportCalls['crashSeen'] }>(
  { open: () => {}, crashSeen: () => Promise.resolve() });

