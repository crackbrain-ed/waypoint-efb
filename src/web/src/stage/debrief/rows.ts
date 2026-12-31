// The shape of what stands under the line of a debrief, as ui/lib/debrief.tsx draws it: the compiler holds the two to each other.
export interface Fact { id: string; label: string; text: string; note?: string; missing?: boolean }
export interface How { title: string; measure: { source: string; age?: string; stale: boolean; method: string; footer?: string } }
export interface ScoreView { id: 'landing' | 'flight'; title: string; number?: { figure: string; of: string }; notes: string[]; parts: { id: string; name: string; points: string | null; of: string; why?: string }[]; how: How }
export interface NoteView { kind: 'good' | 'try'; name: string; text: string; history: string | null; mute: { topic: string; label: string } | null }
type Heights = { at: number; height: number | null }[];
export interface PathView {
  /** Where its minutes begin. */
  start: number;
  label: string; scale: { from: number; to: number }; flown: Heights; plan: Heights; gaps: { from: number; to: number; words: string }[];
  marks: { id: string; plan?: number; flown?: number; planHeight?: number; height?: number; text: string; words?: string; side: 'start' | 'end' }[];
  levels: { height: number; name: string }[]; ticks: { at: number; text: string }[]; from: string; to: string; lineWords: string; empty: string;
}
export interface RealView {
  who: string; facts: Fact[]; lines: { id: string; text: string }[]; credit: string | null;
  compare: { label: string; disabled: boolean; reason: string | null } | null;
  /** Height over the distance. */
  distance: { label: string; scale: { from: number; to: number }; flown: Heights; plan: Heights; real: Heights; from: string; to: string; lineWords: string } | null;
}
export interface Below {
  first: { sub: string; rows: { icon: string; name: string; when: string; next: boolean }[] } | null;
  scores: ScoreView[];
  notes: NoteView[];
  touch: { sub: string; say: string | null; facts: Fact[]; how: How };
  approach: { verdicts: { heading: string; stable: boolean; rows: Fact[] }[]; how: How };
  path: { sub: string; chart: PathView; title: string; facts: Fact[]; how: How };
  real: RealView | null;
  times: { facts: Fact[]; legs: Fact[]; how: How };
  fuel: { reason: string; facts: Fact[]; how: How };
  evening: { text: string; how: How } | null;
  summary: { lines: { id: string; text: string }[]; foot: string | null } | null;
}
/** How it ended, as ui/lib/endSaid.tsx draws it. */
export interface EndLines { title: string; rows: { id: string; name: string | null; seen: string | null }[]; said: string | null; fix: string }
interface Named { id: string; text: string }
export interface EndAskView {
  title: string; note: string;
  end: { label: string; value: string | null; options: Named[]; words: { close: string; reading: string; none: string; most: string; count: (rows: number) => string }; placeholder: string };
  airport: { label: string; hint: string; value: string } | null;
  report: { label: string; value: string | null; options: [Named, Named] } | null;
  save: string; undo: string | null; close: string;
}
