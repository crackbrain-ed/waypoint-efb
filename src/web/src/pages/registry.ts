// The new pages and the parts that stand around every page. Each registers itself with one line in a file of its own: pages/<name>/page.ts,
// and pages/around/<name>.ts. What no page here shows is drawn by the page of today, in the new frame.
import type { ComponentType, ReactNode, RefObject } from 'react';
import type { PageId } from '../page.ts';
import type { ReportKind } from '../report.ts';
import type { Ending } from '../stage/dialogs.ts';
import type { stageModel } from '../stage/model.ts';
import type { LastPlace } from '../stage/values.ts';
import type { Place as Rail } from '../ui/shell/NavRail.tsx';
import type { ReportDraft } from '../useReport.ts';
import type { Actions } from '../wire/actions.ts';
import type { Place } from '../wire/place.ts';
import type { Front } from './fly/front.ts';

/** The snapshot, handed on whole. A page asks the stage model and the maps for what is in it. */
export type Told = Parameters<typeof stageModel>[0];
/** What every page gets. */
export interface PageProps {
  told: Told;
  lost: boolean;
  place: Place;
  actions: Actions;
  /** Nothing moves. */
  still: boolean;
  /** The rail of the frame. */
  nav: ReactNode;
  /** Where on the line the flight was placed last. It outlives the page. */
  last: RefObject<LastPlace | null>;
  /** The ask that was brought forward. */
  front: Front;
  /** Asks before the flight is dropped or ended, as "More" does. */
  onEnding: (next: Ending) => void;
  /** The page of today for the same place, for what is not built here yet. */
  today: ReactNode;
}
export type PlaceId = 'fly' | 'flows' | 'logbook' | 'settings';
/** The four places of the rail. */
export const places: (Rail & { id: PlaceId })[] = [
  { id: 'fly', name: 'Fly', icon: 'flight' }, { id: 'flows', name: 'Flows', icon: 'flows' }, { id: 'logbook', name: 'Logbook', icon: 'logbook' }, { id: 'settings', name: 'Settings', icon: 'settings' },
];

export interface Part<Props> { id: string; load: () => Promise<{ default: ComponentType<Props> }> }
/** `shows`: the pages of today it stands for. `rail`: the place that is marked with it. */
export interface PageEntry extends Part<PageProps> { shows: readonly PageId[]; rail: PlaceId }
/** What a press of any page can open over all of them. App.tsx holds it, also for the page of today, and over a lock. */
export interface Over {
  message: { title: string; body: string; icon?: string } | null;
  onMessageGone: () => void;
  /** The report that is open, and what was typed for it. */
  report: { kind: ReportKind; last: boolean; draft: ReportDraft } | null;
  onReportKeep: (draft: ReportDraft) => void;
  /** `done`: this report is over, and what was typed goes. */
  onReportClose: (done: boolean) => void;
  /** The question about dropping or ending the flight, which "More" asks. */
  ending: Ending | null;
  onEnding: (next: Ending | null) => void;
}
export type AroundProps = Omit<PageProps, 'nav' | 'today' | 'last' | 'front' | 'onEnding'> & { over: Over };
export type AroundEntry = Part<AroundProps>;

/** What the files register, by id. Two with one id, or two for one page, are a fault of the build. */
export function gathered<Entry extends { id: string; shows?: readonly string[] }>(files: Record<string, { default: Entry }>): Entry[] {
  const all = Object.values(files).map((f) => f.default), taken = all.flatMap((e) => [e.id, ...(e.shows ?? []).map((page) => `page:${page}`)]);
  const twice = taken.filter((id, i) => taken.indexOf(id) !== i);
  if (twice.length) throw new Error(twice.join());
  return all.sort((a, b) => a.id.localeCompare(b.id, 'en'));
}
export const pages: readonly PageEntry[] = gathered(import.meta.glob<{ default: PageEntry }>('./*/page.ts', { eager: true }));
export const around: readonly AroundEntry[] = gathered(import.meta.glob<{ default: AroundEntry }>(['./around/*.ts', '!./around/*.test.ts'], { eager: true }));

export const entryFor = (page: PageId, all: readonly PageEntry[] = pages): PageEntry | null => all.find((e) => e.shows.includes(page)) ?? null;
/** The place that is marked. A debrief stands in the Logbook where it was opened there, else in Fly. */
export const placeFor = (page: PageId, fromLogbook: boolean, entry: PageEntry | null = entryFor(page)): PlaceId =>
  (page === 'debrief' && fromLogbook ? 'logbook' : entry?.rail ?? places.find(({ id }) => id === page)?.id ?? 'fly');
