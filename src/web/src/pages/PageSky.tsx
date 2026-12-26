// The sky of a page, over the picture behind it where the pilot chose one. Every frame has it by itself (LineApp.tsx); the page of a flight gives its own light.
import { useContext, type RefObject } from 'react';
import { useAirport, type AirportInfo } from '../airports.ts';
import { skyAcross } from '../sky.ts';
import { GROUND, type SkyNow, type Theme } from '../stage/behind.ts';
import { endsOf, type Heights } from '../stage/light.ts';
import { stageModel } from '../stage/model.ts';
import { skyAirports, skyElsewhere } from '../stage/sky.ts';
import type { LastPlace } from '../stage/values.ts';
import { useStands } from '../ui/lib/moves.ts';
import { SkyGround } from '../ui/shell/SkyGround.tsx';
import { BehindContext, useTheme } from './Behind.tsx';
import type { Told } from './registry.ts';

/** The colours of a sky as they are drawn. Null where a height isn't known. */
export function skyColours(theme: Theme, heights: Heights): SkyNow | null {
  const sky = skyAcross(theme, heights);
  return sky && { colors: [sky.left, sky.middle, sky.right], ground: sky.tone };
}

/** The sky for three heights of the sun. Where one isn't known, and on the last step of the ladder (lineClock.ts), it is the flat ground tone. */
export function SkyOf({ heights }: { heights: Heights }) {
  const theme = useTheme(), { drawn } = useContext(BehindContext), sky = useStands('sky') ? null : skyColours(theme, heights), flat = GROUND[theme];
  // An accent is mixed into the flat ground too, where no sky is known.
  const colors = sky ? sky.colors : drawn?.tint ? [flat, flat, flat] as const : null;
  return <SkyGround colors={colors} ground={sky?.ground ?? (colors && flat)} picture={drawn?.src} veil={drawn?.veil} words={drawn?.words} limits={drawn?.limits} tint={drawn?.tint} />;
}

/** The two airports of the flight, or the last one's departure, with their names and places as soon as the core has told them. */
export function useAirportsOf(told: Told): { from: AirportInfo | null; to: AirportInfo | null } {
  const { from, to } = skyAirports(told);
  return { from: useAirport(from), to: useAirport(to) };
}

/** The light of now at the last known place: the sky of every page but the one of a flight. */
export function useElsewhere(told: Told, last?: RefObject<LastPlace | null>): Heights {
  const { from, to } = useAirportsOf(told), model = stageModel(told, { lost: false, last: last?.current });
  return skyElsewhere(told, endsOf(told, from, to), last?.current ?? null, model.built ? model.line : null);
}

/** Every page but the one of a flight. */
export const PageSky = ({ told, last }: { told: Told; last?: RefObject<LastPlace | null> }) => <SkyOf heights={useElsewhere(told, last)} />;
