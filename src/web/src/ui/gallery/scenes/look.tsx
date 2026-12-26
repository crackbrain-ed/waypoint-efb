import { useMemo, useSyncExternalStore } from 'react';
import { RowGroup } from '../../form/RowGroup.tsx';
import { SettingRows, type Setting } from '../../form/SettingRows.tsx';
import look from '../../../../../../design-system/line/scenes/look.json';
import { AppShell } from '../../shell/AppShell.tsx';
import { Header } from '../../shell/Header.tsx';
import { NavRail } from '../../shell/NavRail.tsx';
import { PLACES } from '../frame.ts';
import { SOFT } from '../../lib/soft.ts';
import { keptLimits } from '../keptLimits.ts';
import { clockInHead, moreInBar, moreInHead } from '../more.tsx';
import { checkPage, LIGHT, LIST, none } from '../page.tsx';
import { SettingsSections } from '../sections.tsx';
import { Sky } from '../weather.tsx';
import bright from '../pictures/bright.svg?no-inline';
import dark from '../pictures/dark.svg?no-inline';
import evening from '../pictures/evening.svg?no-inline';
import morning from '../pictures/morning.svg?no-inline';
import { check as rowsOf } from './settings.tsx';

/**
 * Settings, Look, in the day: the sky, a picture that ships, an own bright one and an own dark one at the limit of the theme, six of six with
 * one still being read, a file that was refused, one being read, and a phone. The rows were worked out once for each theme;
 * pages/settings/lookScene.test.ts holds them to the page. The pictures are the gallery's own.
 */
interface Drawn { rows: Setting[]; behind: { picture: string; veil: number; words: number; fades: boolean; tint: [number, number, number] | null } | null; boxes: string | null; says: string | null }
const PICTURES: Record<string, string> = { bright, dark, evening, morning };
const all = JSON.parse(JSON.stringify(look).replace(/\{(bright|dark|evening|morning)\}/g, (_, name: string) => PICTURES[name])) as Record<string, Record<'dark' | 'light', Drawn>>;
export const views = Object.keys(all);
export const kept: Record<string, [number, number][]> = {
  ...Object.fromEntries(views.map((v) => [v, []])), sky: [[1280, 800], [390, 844]], picture: [[1392, 814], [390, 844]], bright: [[1280, 800]], dark: [[1280, 800]], six: [[1280, 800], [390, 844]], refused: [[1280, 800]], device: [[390, 844]],
};
const theme = () => (document.documentElement.getAttribute('data-wl-theme') === 'light' ? 'light' : 'dark');

export default function Scene({ view = 'sky' }: { view?: string }) {
  const now = useSyncExternalStore(() => () => {}, theme), { rows, behind, boxes, says } = all[view][now], limits = useMemo(() => (behind?.fades ? keptLimits(behind.picture, now, behind.tint) : null), [behind, now]), at = rows.find((r) => r.pictures)!.key;
  return (
    <div style={{ ['--wl-color-box' as string]: boxes ?? undefined, ...(behind ? SOFT[now] : {}) }}>
      <div className="wl-root"><AppShell fixed place="pc" sky={<Sky lights={LIGHT.day} picture={behind ? PICTURES[behind.picture] : undefined} veil={behind?.veil} words={behind?.words} limits={limits} tint={behind?.tint} />}
        nav={<NavRail places={PLACES} value="settings" onPick={none} press="example" label="Places" mark="wayPoint" more={moreInBar} />}
        header={<Header callsign="XAMPLE1" route={<><b>XEXA</b> to <b>XEXB</b></>} meta="Example flight, XTWN" clock="10:24Z" clockMore={clockInHead} more={moreInHead} />}>
        <SettingsSections at="look"><RowGroup title="Look"><SettingRows rows={rows} said={says ? { key: at, text: says } : null} words={{ saving: LIST.reading, saved: LIST.reading }} onPress={none} /></RowGroup></SettingsSections>
      </AppShell></div>
    </div>
  );
}
export const check = (): string[] => [...checkPage(), ...rowsOf()];
