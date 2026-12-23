import { useCallback, useContext, useEffect, useRef, useState } from 'react';
import type { ListCalls, PinSettings, ResetCalls, SetupPost } from '../answer.ts';
import type { PluginCatalogue, SessionSite, SetupView, Snapshot } from '../state.ts';
import { SwitchRow } from './Rows.tsx';
import { usePageBanners } from '../useClosing.ts';
import type { BannerText } from '../viewModel.ts';
import { PopupsContext, usePopups } from '../usePopups.ts';
import { Banner } from './Banner.tsx';
import { useSetup, type SetupCalls } from './FirstRun.tsx';
import { StartHeader } from './Header.tsx';
import { FindHelp } from './FindHelp.tsx';
import { PIN } from '../findHelp.ts';
import { Icon } from './Icon.tsx';
import { LockContext } from './LockButton.tsx';
import { NavRail, PlacesContext, type OpenOnArrival } from './NavRail.tsx';
import { waitWords } from './LockScreen.tsx';
import { PcCard } from './PcOnly.tsx';
import { PhoneCard } from './PhoneCard.tsx';
import { ResetCard } from './ResetCard.tsx';
import { AboutCard } from './AboutCard.tsx';
import { BackupCard } from './BackupCard.tsx';
import { WallpaperCard } from './WallpaperCard.tsx';
import { AirlineLines } from './AirlineLines.tsx';
import { PluginsPage } from './PluginsPage.tsx';
import { NotificationsCard } from './NotificationsCard.tsx';
import { TabletCard } from './TabletCard.tsx';
import { Tip } from './Tip.tsx';
import { tips } from '../tips.ts';
import { PinField, checkNew, codeOf, isPin, waitOf, wordsOf, BAD_PIN } from './PinFields.tsx';

const times = [[1, '1 minute'], [5, '5 minutes'], [15, '15 minutes'], [30, '30 minutes'], [60, '1 hour'], [0, 'Never']] as const;
export const timeWords = (minutes: number) => times.find(([m]) => m === minutes)?.[1] ?? `${minutes} minutes`;

type Area = 'set' | 'change' | 'remove' | 'lockAfter' | null;
interface Draft { current: string; pin: string; repeat: string }
const empty: Draft = { current: '', pin: '', repeat: '' };

/** What wayPoint's own window does, and the PC it runs on. */
function WindowCard({ view, busy, post }: { view: SetupView; busy: boolean; post: (...what: SetupPost) => void }) {
  const { here } = useContext(LockContext);
  const away = here === 'device' ? 'Window settings are changed on the PC.' : undefined;
  return (
    <section className="wp-card wp-card--compact" aria-label="The window">
      <SwitchRow icon="monitor" title="Keep wayPoint on top" on={view.window.onTop} busy={busy || !!away}
        toggle={(on) => post('window', { on })} note={away} />
      <SwitchRow icon="clock" title="Keep the PC awake during a flight" on={view.window.keepAwake} busy={busy || !!away}
        toggle={(keepAwake) => post('window', { keepAwake })}
        note={away ?? 'From Dispatch until 30 minutes after you park. The screen may still turn off.'} />
    </section>
  );
}

// In the order a pilot sets wayPoint up: how it looks, how its window behaves, what it tells you, what it works with, the phone; Reset last, apart.
const tabs = [['look', 'Appearance', 'sun'], ['window', 'Window', 'monitor'], ['notifications', 'Notifications', 'bell'], ['plugins', 'Plugins', 'box'], ['pin', 'Phone and tablet', 'lock'], ['logbook', 'Logbook', 'logbook'], ['general', 'Reset', 'settings'], ['about', 'About', 'info']] as const;
const about: Record<(typeof tabs)[number][0], string> = {
  look: 'Wallpaper, transparency, tips and movement.',
  window: 'How the wayPoint window opens and closes.',
  notifications: 'Which Windows notifications wayPoint sends.',
  plugins: 'Your accounts, the apps wayPoint uses and the aircraft it knows.',
  pin: 'Open wayPoint on a phone or tablet on your Wi-Fi, or in the tablet inside MSFS.',
  logbook: 'A copy of your flights after every flight, in case the file breaks.',
  general: 'Start wayPoint again from the beginning.',
  about: 'The version, the source code, whose data wayPoint uses, and where to report a problem.',
};
type Tab = (typeof tabs)[number][0];

export function Settings({ snapshot, lost, wallpaperThumb, plugins, lists, signIn, opening, onOpened, ...calls }: SetupCalls & {
  plugins: () => Promise<PluginCatalogue>; lists: ListCalls; signIn: (site: SessionSite) => Promise<void>;
  /** A plugin's row to open: a press elsewhere that leads straight to it. */
  opening?: OpenOnArrival | null; onOpened: () => void;
  wallpaperThumb: (id: string) => Promise<Blob | null>; snapshot: Snapshot; lost: boolean; reset?: ResetCalls;
}) {
  const go = useContext(PlacesContext);
  const setup = useSetup(calls);
  const [tab, setTab] = useState<Tab>(opening?.plugin ? 'plugins' : 'look');
  const app = useRef<HTMLDivElement>(null);
  const { popups } = usePopups(app, !!setup.question, false, { pinned: false, hide: () => {} });
  const { pin: api, pinSet, here } = useContext(LockContext);
  const onDevice = here === 'device';
  const [settings, setSettings] = useState<PinSettings | null>(null);
  const [problem, setProblem] = useState<string | null>(null);
  const [area, setArea] = useState<Area>(null);
  const [draft, setDraft] = useState<Draft>(empty);
  const [errors, setErrors] = useState<{ field: keyof Draft | 'lockAfter'; text: string }[]>([]);
  const [wait, setWait] = useState(0);
  const [busy, setBusy] = useState(false);
  const [minutes, setMinutes] = useState(15);

  // On a phone the pages are a row that scrolls: the current one is brought into sight, and nothing else moves.
  const nav = useRef<HTMLElement>(null);
  useEffect(() => {
    const row = nav.current, now = row?.querySelector<HTMLElement>('[aria-current="page"]');
    if (!row || !now || row.scrollWidth <= row.clientWidth) return;
    const { left, right } = now.getBoundingClientRect(), box = row.getBoundingClientRect();
    if (left < box.left || right > box.right) row.scrollLeft += left - box.left - (box.width - (right - left)) / 2;
  }, [tab]);

  const reread = useCallback(() => api.get().then(setSettings, (e) => setProblem(wordsOf(e))), [api]);
  // Also when the PIN is set or removed from another screen or the tray.
  useEffect(() => {
    // An open Change or Remove form no longer fits once the PIN changed elsewhere.
    setArea(null);
    setDraft(empty);
    setErrors([]);
    void reread();
  }, [reread, pinSet]);
  // During a wait the page asks until it is over.
  useEffect(() => {
    if (wait <= 0) return;
    const id = window.setTimeout(() => setWait((w) => Math.max(0, w - 1)), 1000);
    return () => window.clearTimeout(id);
  }, [wait]);

  const toggle = (next: Area) => {
    // Pressing its button again closes it and forgets what was typed.
    setArea(area === next ? null : next);
    setDraft(empty);
    setErrors([]);
    if (next === 'lockAfter' && settings) setMinutes(settings.lockAfterMinutes);
  };
  const type = (field: keyof Draft) => (value: string) => { setDraft({ ...draft, [field]: value }); setErrors([]); };
  const errorFor = (field: string) => errors.find((e) => e.field === field)?.text ?? null;
  const disabled = busy || wait > 0;

  const run = async (field: keyof Draft | 'lockAfter', call: () => Promise<unknown>) => {
    setBusy(true);
    try {
      await call();
      setArea(null);
      setDraft(empty);
      setErrors([]);
      await reread();
    } catch (e) {
      const code = codeOf(e);
      if (code === 'locked') return;
      if (waitOf(e) > 0) setWait(waitOf(e));
      // A wait is drawn from the countdown, never kept as an error text.
      if (code === 'pin-wait') return setErrors([]);
      setErrors([{ field: code === 'wrong-pin' ? (area === 'remove' || area === 'change' ? 'current' : field) : field, text: wordsOf(e) }]);
    } finally {
      setBusy(false);
    }
  };

  const save = async () => {
    if (area === 'set' || area === 'change') {
      if (area === 'change' && !isPin(draft.current)) return setErrors([{ field: 'current', text: BAD_PIN }]);
      const bad = checkNew(draft.pin, draft.repeat);
      if (bad) return setErrors([bad]);
      return run('pin', () => api.set(draft.pin, area === 'change' ? draft.current : undefined));
    }
    if (area === 'remove') {
      if (!isPin(draft.current)) return setErrors([{ field: 'current', text: BAD_PIN }]);
      return run('current', () => api.remove(draft.current));
    }
    return run('lockAfter', () => api.setLockAfter(minutes));
  };

  const told: BannerText[] = [problem, setup.problem].filter((p) => p !== null)
    .map((title) => ({ tone: 'needs-you' as const, icon: 'needs-you', title, body: '' }));
  const lines = usePageBanners(told, snapshot, lost);
  const on = settings?.pinSet ?? false;
  const waitText = wait > 0 ? waitWords(wait) : null;
  const form = (children: React.ReactNode, label: string, danger = false) => (
    <div className="wp-conn__edit" hidden={false}>
      {children}
      {waitText && <p className="wp-field__error">{waitText}</p>}
      <div className="wp-conn__edit-row">
        <button type="button" className={danger ? 'wp-button wp-button--sm' : 'wp-button wp-button--primary wp-button--sm'} disabled={disabled}
          onClick={() => void save()}>{label}</button>
      </div>
    </div>
  );
  return (
    <PopupsContext.Provider value={popups}>
    <div className="wp-app" ref={app}>
      <NavRail snapshot={snapshot} page="settings" />
      <StartHeader now={snapshot.now} place="settings" update={snapshot.flight ? undefined : snapshot.update} />
      <Banner banners={lines} />
      <main className="wp-app__main">
        <div className="wp-app__content wp-connections">
          <div className="wp-connections__head">
            <h1 className="wp-connections__title" tabIndex={-1}>Settings</h1>
            <p className="wp-connections__sub">How wayPoint looks, opens and tells you things. What it does for you is in Flows.</p>
          </div>
          <div className="wp-settings">
          <nav ref={nav} className="wp-tabs wp-tabs--side wp-settings__nav" aria-label="Settings pages">
            {tabs.map(([id, name, icon]) => (
              <a className={id === 'general' ? 'wp-tab wp-tab--apart' : 'wp-tab'} href="#" key={id} aria-current={id === tab ? 'page' : undefined} onClick={(e) => {
                e.preventDefault();
                // A row that was to open and has not yet is not opened on a later visit.
                if (id !== tab) onOpened();
                setTab(id);
              }}>
                <Icon name={icon} />{name}
              </a>
            ))}
          </nav>
          <div className="wp-settings__panel">
          <div className="wp-settings__head">
            <h2 className="wp-settings__title">{tabs.find(([id]) => id === tab)![1]}</h2>
            <p className="wp-settings__sub">{about[tab]}</p>
          </div>
          {tab === 'pin' && (__TABLET__ ? <PcCard label="Phone, tablet and PIN" rows={[['tablet', 'Open wayPoint on my phone or tablet'], ['lock', 'PIN, and when wayPoint locks'], ['tablet', "In the sim's tablet"]]} /> : <PhoneCard />)}
          {tab === 'pin' && !__TABLET__ && settings && (
            <section className="wp-card wp-card--compact" aria-label="PIN">
              <div className="wp-list-row">
                <span className="wp-list-row__lead"><span className="wp-icon-tile wp-icon-tile--sm" data-tint="slate"><Icon name="lock" /></span></span>
                <span className="wp-list-row__main">
                  <span className="wp-list-row__title">PIN<Tip id="tip-pin" about="the PIN">{tips.pin}</Tip></span>
                  <span className="wp-list-row__meta">{on ? 'On' : 'Off'}</span>
                </span>
                <span />
                <span className="wp-list-row__trail">
                  {onDevice ? (
                    <span className="wp-list-row__meta">The PIN is changed on the PC.</span>
                  ) : on ? (
                    <>
                      <button type="button" className="wp-button wp-button--ghost wp-button--sm" aria-expanded={area === 'change'} onClick={() => toggle('change')}>Change</button>
                      <button type="button" className="wp-button wp-button--ghost wp-button--sm" aria-expanded={area === 'remove'} onClick={() => toggle('remove')}>Remove</button>
                    </>
                  ) : (
                    <button type="button" className="wp-button wp-button--sm" aria-expanded={area === 'set'} onClick={() => toggle('set')}>Set</button>
                  )}
                </span>
                {area === 'set' && form(<>
                  <PinField id="pin-new" label="New PIN" help="4 to 8 digits." value={draft.pin} error={errorFor('pin')} disabled={disabled} onChange={type('pin')} />
                  <PinField id="pin-repeat" label="Repeat the PIN" value={draft.repeat} error={errorFor('repeat')} disabled={disabled} onChange={type('repeat')} onEnter={() => void save()} />
                  <FindHelp id={PIN} />
                </>, 'Save')}
                {area === 'change' && form(<>
                  <PinField id="pin-current" label="Current PIN" value={draft.current} error={errorFor('current')} disabled={disabled} onChange={type('current')} />
                  <PinField id="pin-new" label="New PIN" help="4 to 8 digits." value={draft.pin} error={errorFor('pin')} disabled={disabled} onChange={type('pin')} />
                  <PinField id="pin-repeat" label="Repeat the PIN" value={draft.repeat} error={errorFor('repeat')} disabled={disabled} onChange={type('repeat')} onEnter={() => void save()} />
                </>, 'Save')}
                {area === 'remove' && form(
                  <PinField id="pin-current" label="Current PIN" value={draft.current} error={errorFor('current')} disabled={disabled} onChange={type('current')} onEnter={() => void save()} />,
                  'Remove PIN', true,
                )}
              </div>
              {on && (
                <div className="wp-list-row">
                  <span className="wp-list-row__lead"><span className="wp-icon-tile wp-icon-tile--sm" data-tint="slate"><Icon name="clock" /></span></span>
                  <span className="wp-list-row__main">
                    <span className="wp-list-row__title">Lock after</span>
                    <span className="wp-list-row__meta">{timeWords(settings.lockAfterMinutes)}</span>
                  </span>
                  <span />
                  <span className="wp-list-row__trail">
                    {onDevice ? <span className="wp-list-row__meta">The PIN is changed on the PC.</span> : (
                      <button type="button" className="wp-button wp-button--ghost wp-button--sm" aria-expanded={area === 'lockAfter'} aria-label="Change lock after"
                        onClick={() => toggle('lockAfter')}>Change</button>
                    )}
                  </span>
                  {area === 'lockAfter' && form(
                    <div className="wp-radio-group" role="radiogroup" aria-label="Lock after">
                      {times.map(([value, words]) => (
                        <label className="wp-choice" key={value}>
                          <button type="button" className="wp-radio" role="radio" aria-checked={minutes === value} aria-labelledby={`lock-${value}`}
                            tabIndex={minutes === value ? 0 : -1} onClick={() => setMinutes(value)} />
                          <span className="wp-choice__label" id={`lock-${value}`}>{words}</span>
                        </label>
                      ))}
                    </div>,
                    'Save',
                  )}
                </div>
              )}
            </section>
          )}
          {tab === 'pin' && !__TABLET__ && <TabletCard />}
          {tab === 'look' && setup.view && <WallpaperCard view={setup.view} snapshot={snapshot} busy={setup.busy} post={setup.post} thumb={wallpaperThumb} />}
          {tab === 'notifications' && setup.view && <NotificationsCard view={setup.view} busy={setup.busy} post={setup.post} />}
          {tab === 'plugins' && (
            <PluginsPage get={plugins} sessions={snapshot.sessions} lost={lost} setup={setup} arrival={opening} onArrived={onOpened}
              signIn={(site) => { setProblem(null); signIn(site).catch((e: Error) => setProblem(e.message || null)); }}
              toFlows={(line) => go('flows', { line })}
              under={{ airline: snapshot.lists && (
                <AirlineLines airline={snapshot.lists.airline ?? null} busy={snapshot.lists.at === 'reading'} choose={() => void lists.choose().catch(() => {})}
                  switchTo={lists.switchAirline && ((id, name) => void lists.switchAirline!(id, name).catch(() => {}))} />
              ) }} />
          )}
          {tab === 'logbook' && (__TABLET__ ? <PcCard label="Backup" rows={[['logbook', 'Backups of your logbook']]} /> : <BackupCard notice={snapshot.backup} />)}
          {tab === 'general' && (__TABLET__ ? <PcCard label="Reset" rows={[['undo', 'Reset wayPoint']]} /> : <ResetCard calls={calls.reset} />)}
          {tab === 'about' && <AboutCard update={snapshot.update} flying={!!snapshot.flight} onDevice={onDevice} />}
          {tab === 'window' && (__TABLET__ ? <PcCard label="The window" rows={[['monitor', 'Keep wayPoint on top'], ['clock', 'Keep the PC awake during a flight']]} />
            : setup.view && <WindowCard view={setup.view} busy={setup.busy} post={(...what) => void setup.post(...what)} />)}
          </div>
          </div>
        </div>
      </main>
      {setup.question}
    </div>
    </PopupsContext.Provider>
  );
}
