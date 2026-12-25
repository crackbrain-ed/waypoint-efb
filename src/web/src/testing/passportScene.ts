// The passport and the rhythm as the scenes of the gallery hold them.
import { source } from './dom.ts';
import type { Insights } from '../state.ts';
import { airports } from './logbookViews.ts';

const { chart, passportOf, rhythmOf, words } = await source('/src/stage/insights/passport.ts') as typeof import('../stage/insights/passport.ts');
const { skylineOf } = await source('/src/ui/lib/skyline.ts') as typeof import('../ui/lib/skyline.ts');
const countryOf = (code: string) => airports.find((a) => a.icao === code)?.country ?? null;
export function drawnPassport(view: Insights) {
  const { says, stamps } = passportOf(view, countryOf), { says: week, ...bars } = rhythmOf(view);
  return {
    passport: { title: words.passport, link: words.airports, says, stamps: stamps.map((s) => ({ ...s, drawing: skylineOf(s.code).replace('sky-', '') })), empty: words.empty },
    rhythm: { title: words.rhythm, link: words.evenings, says: week, bars: { ...chart, ...bars } },
  };
}
