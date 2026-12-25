// The sky of a page. A page gives it to its frame: <AppShell sky={<PageSky told={told} last={last} />}>. The page of a flight has its own light.
import { useSyncExternalStore, type RefObject } from 'react';
import { useAirport, type AirportInfo } from '../airports.ts';
import { skyAcross } from '../sky.ts';
import { endsOf, type Heights } from '../stage/light.ts';
import { stageModel } from '../stage/model.ts';
import { skyAirports, skyElsewhere } from '../stage/sky.ts';
import type { LastPlace } from '../stage/values.ts';
import type { Theme } from '../ui/base/theme.ts';
import { SkyGround } from '../ui/shell/SkyGround.tsx';
import type { Told } from './registry.ts';

const themeNow = (): Theme => (document.documentElement.getAttribute('data-wl-theme') === 'light' ? 'light' : 'dark');
function onTheme(told: () => void) {
  const watch = new window.MutationObserver(told);
  watch.observe(document.documentElement, { attributes: true, attributeFilter: ['data-wl-theme'] });
  return () => watch.disconnect();
}

/** The sky for three heights of the sun. Where one isn't known it is the flat ground tone. */
export function SkyOf({ heights }: { heights: Heights }) {
  const sky = skyAcross(useSyncExternalStore(onTheme, themeNow), heights);
  return <SkyGround colors={sky && [sky.left, sky.middle, sky.right]} ground={sky?.tone} />;
}

/** The two airports of the flight, or the last one's departure, with their names and places as soon as the core has told them. */
export function useAirportsOf(told: Told): { from: AirportInfo | null; to: AirportInfo | null } {
  const { from, to } = skyAirports(told);
  return { from: useAirport(from), to: useAirport(to) };
}

/** Every page but the one of a flight: the light of now at the last known place. */
export function PageSky({ told, last }: { told: Told; last?: RefObject<LastPlace | null> }) {
  const { from, to } = useAirportsOf(told), model = stageModel(told, { lost: false, last: last?.current });
  return <SkyOf heights={skyElsewhere(told, endsOf(told, from, to), last?.current ?? null, model.built ? model.line : null)} />;
}
