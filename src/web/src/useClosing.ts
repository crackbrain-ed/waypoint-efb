import { createContext, useContext } from 'react';
import type { Snapshot } from './state.ts';
import { useBackupLine } from './useBackup.ts';
import { appBanner, countdownBanner, pageBanners, type BannerText } from './viewModel.ts';

/**
 * The two buttons of a countdown, "Keep them open" and "Leave it to me", and what the core said if it refused one;
 * `App.tsx` holds them for every page.
 */
export interface Closing {
  keep(round: number): void;
  refused: string | null;
  leave(flightId: string, round: number): void;
  leaveRefused: string | null;
  /** "Stop", for the countdown to connecting or disconnecting vPilot. */
  stop(flightId: string, round: number): void;
  stopRefused: string | null;
}
export const ClosingContext = createContext<Closing>({ keep: () => {}, refused: null, leave: () => {}, leaveRefused: null, stop: () => {}, stopRefused: null });

/** The answer to an app's notice, and what the core said if it refused one; held by `App.tsx` for every page. */
export interface AppAnswers {
  answer(key: string, start: boolean): void;
  refused: { key: string; words: string } | null;
}
export const AppAnswersContext = createContext<AppAnswers>({ answer: () => {}, refused: null });

export function usePageBanners(told: BannerText[], s: Snapshot | null, socketLost: boolean, onFlight = false): BannerText[] {
  const { keep, refused, leave, leaveRefused, stop, stopRefused } = useContext(ClosingContext);
  const app = useContext(AppAnswersContext);
  const backup = useBackupLine(onFlight || socketLost ? undefined : s?.backup);
  const refusals = [stopRefused, leaveRefused, refused].filter((words): words is string => !!words);
  const all: BannerText[] = [...refusals.map((title): BannerText => ({ tone: 'needs-you', icon: 'needs-you', title, body: '' })), ...backup, ...told];
  const notice = appBanner(s, socketLost, app.answer, app.refused);
  return pageBanners(all, s, socketLost, onFlight, keep, leave, __TABLET__ ? leftToPc(notice) : notice, stop);
}

/** The question about a program that has changed is answered on the PC: the tablet tells it only. */
const leftToPc = (line: BannerText | null): BannerText | null => line?.second ? { ...line, body: 'An update does that too. Answer on the PC.', action: undefined, second: undefined } : line;

/** For a question's dialog, which leaves the page behind it inert. */
export function useCountdown(s: Snapshot | null, socketLost: boolean): { countdown: BannerText | null; refused: string | null } {
  const { keep, refused, leave, leaveRefused, stop, stopRefused } = useContext(ClosingContext);
  return { countdown: countdownBanner(s, socketLost, keep, leave, stop), refused: stopRefused ?? leaveRefused ?? refused };
}
