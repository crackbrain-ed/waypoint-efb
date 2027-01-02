// wayPoint itself: its version and the update, the report, the two resets, and the pages about it.
import { finishing, flightOpen, overOnStand } from '../flightEnd.ts';
import { DOWNLOAD, newerName, updateWords } from '../update.ts';
import type { SetupView, Snapshot } from '../state.ts';
import { BUILD, VERSION } from '../version.ts';
import { formatTime, shortDate } from '../wire/format.ts';
import { say } from '../wire/names.ts';
import { live, reset as readReset, setup } from '../wire/select.ts';
import { orUnread, PC_ONLY, pcRow, saidOnce, switchRow, unreadRow, type OutLink, type RowPress, type SettingRow, type Where } from './settings.ts';

export type ResetView = Parameters<typeof readReset.allowed>[0];
export type ResetKind = 'settings' | 'everything';
export const VERSION_ROW = 'waypoint-version';
export interface WaypointTold {
  s: Snapshot;
  /** Null until the settings are read. */
  view: SetupView | null;
  where: Where;
  reset: ResetView | null;
  why: string | null;
  /** The core was asked too early: what it said, for as long as it holds. */
  early: string | null;
}

/** Why an update and a reset wait for a flight; null: they need not. */
export const updateWaits = (s: Snapshot): string | null => (!flightOpen(s) ? null : finishing(s) ? FINISHING : overOnStand(s) ? atItsEnd(s) : 'It can wait until after the flight.');
const FINISHING = 'It can wait until wayPoint has finished your flight.';
/** What is the pilot's is named with its place. The core says the same (Snapshot.WaitsFor). */
function atItsEnd(s: Snapshot): string {
  const report = live.report(s), question = live.endQuestion(s);
  if (!question && report && report.sends !== 'works') return 'Your flight report is still open. Answer it on Fly first.';
  if (question || live.asks(s)?.some((a) => a.state === 'current' && !a.countdown && a.window !== 'working')) return 'Your last flight still asks you something. Answer it on Fly first.';
  return live.recorder(s) === 'failed' ? "wayPoint can't save your last flight. Press Fly on from here on Fly first." : FINISHING;
}

/** During a flight an update waits: the row tells of it and has no press that puts it in. */
function versionRow({ s, where, early }: WaypointTold): SettingRow {
  const update = live.update(s), row: SettingRow = { key: VERSION_ROW, label: 'Version', state: `${VERSION}, build ${BUILD}, MIT licence` };
  if (where === 'tablet' || !update) return { ...row, ...(where === 'tablet' && { elsewhere: PC_ONLY }) };
  const { state, checkedAt, couldNotCheck } = update, later = updateWaits(s), flying = later !== null, pc = where === 'pc', { title, body } = updateWords(update);
  const says = state === 'newer' ? `${title}. ${flying ? later : body}`
    : state === 'installing' ? `Getting wayPoint ${newerName(update)}. It closes and starts again by itself.`
      : state === 'ready' ? `Version ${newerName(update)} is ready. ${flying ? later : 'Restart to update.'}`
        : couldNotCheck ? null : state === 'latest' ? 'This is the latest version.' : state === 'ahead' ? 'This build is newer than the published one.' : null;
  const idle = state !== 'installing' && state !== 'ready', puts = !flying && (state === 'ready' || (state === 'newer' && update.inApp));
  const press = (what: 'check' | 'install', text: string): RowPress => ({ press: 'update.press', args: { press: what }, text });
  // A newer one that can wait is not looked for again during the flight.
  const look = pc && idle && !early && !(flying && state === 'newer') ? press('check', 'Check now') : null, install = pc && puts ? press('install', state === 'ready' ? 'Restart' : 'Update and restart') : null;
  const note = [says, couldNotCheck && (early ? 'Not checked.' : 'Not checked. Try again later.'), early].filter(Boolean).join(' ');
  return {
    ...row, note: note || undefined, ...(puts && !pc && { elsewhere: PC_ONLY }), ...(idle && checkedAt && { more: `Last checked ${formatTime(checkedAt)}` }),
    ...((install || look) && { control: { kind: 'button', quiet: true, ...(install ?? look)! } }), ...(install && look && { links: [look] }),
    ...(!flying && state === 'newer' && !update.inApp && { under: [{ key: 'waypoint-download', label: '', outs: [{ url: DOWNLOAD, words: 'Open the download page', press: 'set.page', page: ['about-releases'] }] }] }),
  };
}

/** Whether wayPoint tells of newer versions of the pilot's apps, and of which day its list is. Without a list there is no line about one. */
function appVersionsRows({ s, view, where }: WaypointTold): SettingRow[] {
  const key = 'waypoint-appVersions', label = 'Tell me about newer versions of my apps';
  if (where === 'tablet') return [pcRow(key, label)];
  if (!view) return [];
  const { on = true, made, tooOld, projects } = setup.appVersions(view) ?? {};
  const row = switchRow({ key, label, note: `Every 6 hours wayPoint fetches one list of version numbers from its GitHub project. It compares them on this PC. ${projects ? 'GitHub is asked only about the projects you named in Flows.' : 'Nothing about your apps is sent.'}`, on, press: 'set.appVersions', mayPress: where === 'pc' });
  return orUnread(s, [made ? { ...row, more: tooOld ? `List of ${shortDate(made)}, too old to use.` : `List of ${shortDate(made)}.` } : row]);
}

const RESETS: readonly { kind: ResetKind; label: string; text: string; note: string }[] = [
  { kind: 'settings', label: 'Reset settings', text: 'Reset', note: 'Back to the first start: settings, flows, accounts and sign-ins go. The logbook stays.' },
  { kind: 'everything', label: 'Erase everything', text: 'Erase', note: 'The same, plus the logbook, its backups, recorded flights and logs.' },
];
export const resetKey = (kind: ResetKind) => `reset-${kind}`;
export const resetTitle = (kind: ResetKind): string => RESETS.find((r) => r.kind === kind)!.label;
export const resetSays = (kind: ResetKind): string => (kind === 'everything' ? "wayPoint erases everything it keeps on this PC, and that can't be taken back. It goes back to its first start."
  : 'wayPoint goes back to its first start. Your flights stay.');

function resetRows({ where, reset, why }: WaypointTold): SettingRow[] {
  if (where === 'tablet') return [pcRow('reset', 'Reset wayPoint')];
  const pc = where === 'pc';
  if (pc && !reset) return [unreadRow('reset', 'Reset wayPoint', why, 'set.reset.read')];
  const may = !!reset && readReset.allowed(reset), reason = pc && !may ? readReset.reason(reset!) : null;
  const rows: SettingRow[] = [
    ...RESETS.map(({ kind, label, text, note }): SettingRow => ({ key: resetKey(kind), label, note, ...(pc ? { still: !may, control: { kind: 'button', press: 'set.reset.open', args: { kind }, text, name: label } } : { elsewhere: PC_ONLY }) })),
  ];
  const text = reason ?? say('Nothing on {airline}, {planner} or {network} is cancelled. The sim, your apps and the {client} plugin stay.');
  return text ? [...rows, { key: 'reset-never', label: '', text }] : rows;
}

/** `about`: the pages about wayPoint and its data, and what the law asks for. The page gives them: products are named there. */
export function waypointRows(told: WaypointTold, about: { links: OutLink[]; legal: string }): SettingRow[] {
  return saidOnce([
    versionRow(told),
    ...appVersionsRows(told),
    { key: 'waypoint-report', label: 'Problems and ideas', control: { kind: 'button', press: 'report.open', args: { kind: 'problem' }, text: 'Report a problem' }, links: [{ press: 'report.open', args: { kind: 'idea' }, text: 'Suggest an improvement' }] },
    ...resetRows(told),
    { key: 'waypoint-pages', label: '', outs: about.links },
    { key: 'waypoint-legal', label: '', text: about.legal },
  ]);
}
