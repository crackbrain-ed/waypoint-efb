import { createContext, useContext, useEffect, useState } from 'react';
import type { ReportFact, ReportKind, ReportTyped } from './report.ts';
import type { Snapshot } from './state.ts';
import type { BannerText } from './viewModel.ts';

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

/** The quiet line on Fly after a crash, with no flight open. Either press takes it away, on every screen. */
export function useCrashLine({ crashedLastTime, offer }: Snapshot): BannerText[] {
  const { open, crashSeen } = useContext(ReportContext);
  const [answered, setAnswered] = useState(false);
  // A page stays open over wayPoint's next start, and that one may follow a crash again.
  useEffect(() => { if (!crashedLastTime) setAnswered(false); }, [crashedLastTime]);
  // The core offers a start exactly while no flight is open.
  if (!crashedLastTime || !offer || answered) return [];
  const answer = () => {
    setAnswered(true);
    // Not heard: it is asked again.
    crashSeen().catch(() => setAnswered(false));
  };
  return [{
    tone: 'neutral', icon: 'info', title: 'wayPoint stopped unexpectedly last time.', body: '',
    action: { label: 'Report it', run: () => { answer(); open('problem', true); } },
    second: { label: 'Not now', run: answer },
  }];
}
