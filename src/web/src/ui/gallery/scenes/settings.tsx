import { useLayoutEffect } from 'react';
import { Button } from '../../base/Button.tsx';
import { Row } from '../../form/Row.tsx';
import { RowGroup } from '../../form/RowGroup.tsx';
import { SettingRows, type Setting } from '../../form/SettingRows.tsx';
import { AppShell } from '../../shell/AppShell.tsx';
import { Header, type HeaderProps } from '../../shell/Header.tsx';
import { NavRail, type Place } from '../../shell/NavRail.tsx';
import settings from '../../../../../../design-system/line/scenes/settings.json';
import { clockInHead, moreInBar, moreInHead } from '../more.tsx';
import { check as rows } from './Row.tsx';

/**
 * Accounts and Plugins of the Settings page, from data that was worked out once: `accounts` as the page opens, `open` with two of them
 * open, `keys` with a saved key and a sign-in, `keysOnDevice` the same on a phone, `kept` with a key whose plugin is out, `plugins`,
 * `apps` and `aircraft` further down, `device` on a phone. The other groups: `top`, `samples`,
 * `phoneOff` with the PIN to be set, `phone`, `pin`, `logbook`, `waypoint` and the same on a phone or in flight. pages/settings/settingsScene.test.ts holds the data to the page.
 */
interface Drawn {
  title: string;
  places: Place[];
  place: 'pc' | 'device';
  header: HeaderProps;
  accounts: Setting[];
  parts: { title: string; note?: string; end?: { press: string; text: string; name?: string }; rows: Setting[] }[];
  window: Setting[];
  notify: { rows: Setting[]; flight: Setting[] };
  phone: Setting[];
  logbook: Setting[];
  waypoint: Setting[];
  /** The heading the page is scrolled to. */
  to: string | null;
}
/** An invented address of the PC. No address stands in the design system. */
const PHONE = 'http://192.168.0.20:48800';
const all = JSON.parse(JSON.stringify(settings).replaceAll('{phone}', PHONE)) as Record<string, Drawn>, words = { saving: 'Saving', saved: 'Saved' };
export const views = ['accounts', 'open', 'keys', 'keysOnDevice', 'kept', 'plugins', 'apps', 'aircraft', 'device', 'top', 'samples', 'phoneOff', 'phone', 'pin', 'logbook', 'waypoint', 'topOnDevice', 'phoneOnDevice', 'waypointInFlight'];

export default function Scene({ view = 'accounts' }: { view?: string }) {
  const { title, places, place, header, accounts, parts, to, window: own, notify, phone, logbook, waypoint } = { ...all.accounts, ...all[view] };
  const draw = (rows: Setting[], wires?: { control: string; version: string }) => <SettingRows rows={rows} words={words} onPress={() => {}} wires={wires} link={(l) => <a className="wl-button wl-button--link" data-press={l.press ?? 'acct.find'} href={`https://${l.url}`} target="_blank" rel="noreferrer">{l.words}</a>} />;
  useLayoutEffect(() => {
    const at = [...document.querySelectorAll('h2, h3')].find((h) => h.textContent === to), page = document.querySelector('.wl-app-shell__page');
    const go = () => { if (at && page) page.scrollTop += at.getBoundingClientRect().top - page.getBoundingClientRect().top - 24; };
    go();
    // A picture of another width is taken of the same page.
    window.addEventListener('resize', go);
    return () => window.removeEventListener('resize', go);
  }, [to]);
  return (
    <div className="wl-root">
      <AppShell title={title} place={place} nav={<NavRail places={places} value="settings" onPick={() => {}} press="nav.place" label="Places" mark="wayPoint" more={moreInBar} />} header={<Header {...header} clockMore={clockInHead} more={moreInHead} />}>
        <div className="wl-page-settings">
          <RowGroup title="Look"><Row label="Wallpaper, tips and movement" note="Also the colours over the wallpaper, and the Charts button."><Button kind="link" press="set.today" onPress={() => {}}>The other settings, as today</Button></Row></RowGroup>
          <div data-v="set.rows"><RowGroup title="Window">{draw(own)}</RowGroup></div>
          <div data-v="set.rows"><RowGroup title="Notifications" parts={[{ title: 'In flight', rows: draw(notify.flight) }]}>{draw(notify.rows)}</RowGroup></div>
          <div data-v="acct.rows"><RowGroup title="Accounts">{draw(accounts)}</RowGroup></div>
          <div data-v="plg.rows"><RowGroup title="Plugins" parts={parts.map(({ end, rows, ...part }) => ({ ...part, rows: draw(rows, { control: 'plg.use', version: 'plg.version' }), end: end && <Button kind="link" press={end.press} name={end.name} onPress={() => {}}>{end.text}</Button> }))} /></div>
          <div data-v="set.rows"><RowGroup title="Phone and tablet">{draw(phone)}</RowGroup></div>
          <div data-v="set.rows"><RowGroup title="Logbook">{draw(logbook)}</RowGroup></div>
          <div data-v="set.rows"><RowGroup title="wayPoint">{draw(waypoint)}</RowGroup></div>
        </div>
      </AppShell>
    </div>
  );
}

/** Every control stands inside its row and has a name of its own; nothing of a row lies on another part of it. */
export function check(): string[] {
  const wrong = rows().filter((w) => !w.startsWith('a control without'));
  const names = [...document.querySelectorAll('.wl-page-settings [data-press]')].map((c) => c.getAttribute('aria-label') ?? (c as HTMLInputElement).labels?.[0]?.textContent ?? document.getElementById(c.getAttribute('aria-labelledby') ?? '')?.textContent ?? c.textContent);
  const twice = names.filter((n, i) => names.indexOf(n) !== i);
  if (names.some((n) => !n) || twice.length) wrong.push(`controls without a name of their own: ${twice.join(', ')}`);
  for (const row of document.querySelectorAll('.wl-row')) {
    const parts = [...row.querySelectorAll(':scope > .wl-row__text, :scope > .wl-row__version, :scope > :not(.wl-row__text, .wl-row__version, .wl-row__under, svg)')].map((p) => p.getBoundingClientRect()).filter((b) => b.width);
    for (const [i, a] of parts.entries()) for (const b of parts.slice(i + 1)) if (a.left < b.right - 1 && b.left < a.right - 1 && a.top < b.bottom - 1 && b.top < a.bottom - 1) wrong.push(`two parts of "${row.querySelector('.wl-row__name')!.textContent}" lie on each other`);
  }
  return wrong;
}
