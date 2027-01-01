// A row of the Settings page as data: what it says, its one control with the press of the maps it makes, and the rows that open under it.
import { CHECK_AGAIN, UNREAD_STATE } from '../phrases.ts';
import type { SkyNow } from './behind.ts';
import type { PluginCatalogue, PluginRoute, SetupView, Snapshot } from '../state.ts';
import type { PcPage } from '../onThePc.ts';
import { live } from '../wire/select.ts';

/** What the core said last, and how the page stands. */
export interface Told {
  s: Snapshot;
  view: SetupView;
  catalogue: PluginCatalogue;
  /** The list was read once and not again since: what the rows said then is not today's. */
  stale: boolean;
  lost: boolean;
  place: 'pc' | 'device';
  /** The rows that are open, by their key. */
  open: ReadonlySet<string>;
  /** The key of this plugin was refused by its service. */
  refused?: string | null;
}

/** What is typed, as it is sent; or why it is not. */
export type Checked = { value: string | number } | { says: string };
/** `name`: what a screen reader says in place of the text. `opens`: whether what it opens is open. */
export interface RowPress { press: string; args: Record<string, unknown>; text: string; name?: string; opens?: boolean }
export type RowControl =
  | { kind: 'switch'; press: string; args: Record<string, unknown>; name: string; on: boolean }
  | ({ kind: 'button'; quiet?: boolean } & RowPress)
  | { kind: 'field'; press: string; args: Record<string, unknown>; type: 'text' | 'number' | 'secret'; value: string; hint?: string; /** So many signs at most. */ most?: number; text: string; name: string; check: (typed: string) => Checked }
  | { kind: 'box'; press: string; args: Record<string, unknown>; value: string | null; hint: string; explain?: string; options: { id: string; text: string; swatch?: string }[]; close: string; none: string }
  | { kind: 'choice'; press: string; args: Record<string, unknown>; value: string; options: [RowOption, RowOption] | [RowOption, RowOption, RowOption] }
  /** `limit`: the id of its highest value in the maps. `closed`: it stands at its end and can't be moved. */
  | { kind: 'slider'; press: string; args: Record<string, unknown>; value: number; min: number; max: number; step?: number; unit: string; limit?: string; closed?: boolean };
interface RowOption { id: string; text: string }
/** The pictures to choose from, in place of a row. */
export interface RowPictures {
  press: string; label: string; value: string; options: { id: string; name: string; icon?: string; sky?: SkyNow | null; src?: string; loading?: boolean; removable?: boolean }[];
  add?: { text: string; press: string; busy?: boolean; disabled?: boolean }; full?: string; remove?: { text: string; press: string }; busy?: string; note?: string;
}

export interface SettingRow {
  /** Its own on the page: what is open, what is saved and where the focus goes are known by it. */
  key: string;
  label: string;
  sign?: { icon: string } | { app: string };
  /** The version of a program on this PC. */
  detail?: string;
  state?: string;
  tone?: 'caution';
  links?: RowPress[];
  note?: string;
  more?: string;
  version?: string;
  wide?: boolean;
  /** The id of its value in the maps. */
  wire?: string;
  /** Nothing can be pressed in it now. */
  still?: boolean;
  control?: RowControl;
  /** The steps of "Where do I find it?", in place of a control. */
  steps?: { press: RowPress; list: string[]; cant: string; link: { url: string; words: string; page: PcPage } | null };
  /** In place of a row: the fields of a PIN, an address for a camera, pages outside, a paragraph, what Windows shows. */
  pins?: PinFields;
  code?: { text: string; label: string };
  outs?: OutLink[];
  pictures?: RowPictures;
  text?: string;
  /** Only the PC changes it: a sign stands in the place of its control, and this is the sign's word. With `text` it is the line that tells what the sign is. */
  elsewhere?: string;
  samples?: { app: string; title: string; body: string; when: string; buttons: string[]; label: string }[];
  under?: SettingRow[];
}
/** What was typed stands in the fields only: `check` is told it, and nothing here holds it. `field` is the place of a field. */
export interface PinFields {
  press: string; fields: { id: string; label: string; help?: string }[]; text: string; keys: { label: string; clear: string; back: string };
  check: (typed: readonly string[]) => { field: number; text: string } | null;
  wrong?: { field: number; text: string } | null;
  waits?: string;
}
/** A page outside: its address for a browser, and its name for the program, which opens it from the tablet. Without a name the tablet has no link. */
export interface OutLink { url: string; words: string; press: string; page?: PcPage }

/** The setting that stands on Flows, under the connection, and not a second time in Plugins. */
export const DISCONNECT_AFTER = 'disconnectAfter';
export const ON_THE_PC = 'Change this on the PC.', PC_ONLY = 'Changed on the PC only.';
export const NOT_READ = 'Not known';

/** Where the page stands. The tablet is a screen of this PC, but what a phone leaves to the PC it leaves too. */
export type Where = 'pc' | 'device' | 'tablet';
/** One switch; without a press where only the PC may change it. */
export const switchRow = ({ key, label, note, on, press, args = {}, mayPress = true }: { key: string; label: string; note?: string; on: boolean; press: string; args?: Record<string, unknown>; mayPress?: boolean }): SettingRow => (
  mayPress ? { key, label, note, control: { kind: 'switch', press, args, name: label, on } } : { key, label, note, state: on ? 'On' : 'Off', elsewhere: PC_ONLY });
/** A row whose setting is not told here: the PC alone reads and changes it. */
export const pcRow = (key: string, label: string): SettingRow => ({ key, label, elsewhere: PC_ONLY });

const signs = (rows: readonly SettingRow[]): SettingRow[] => rows.flatMap((row) => [...(row.elsewhere ? [row] : []), ...signs(row.under ?? [])]);
/**
 * The line over a group's rows that tells once what their sign is, where several have it. `could`: the same rows with all of them open,
 * so that the line doesn't come and go with the second sign. While no sign shows there is nothing to tell.
 */
export function overRows(rows: readonly SettingRow[], could = rows): SettingRow[] {
  const [first, second] = signs(could);
  return second && signs(rows).length ? [{ key: `${first.key}-over`, label: '', text: PC_ONLY, elsewhere: PC_ONLY }] : [];
}
/** The rows of a group with that line. Without it the first row with the sign says in words where it is changed, also when it is one that was opened. */
export function saidOnce(rows: readonly SettingRow[], could = rows): SettingRow[] {
  const over = overRows(rows, could);
  if (over.length) return [...over, ...rows];
  let said = false;
  const say = (row: SettingRow): SettingRow => {
    if (said) return row;
    if (row.elsewhere) { said = true; return { ...row, more: [row.more, ON_THE_PC].filter(Boolean).join(' ') }; }
    return row.under ? { ...row, under: row.under.map(say) } : row;
  };
  return rows.map(say);
}
/** Nothing was read: why, and the press that reads it again. Without a reason it is on its way. */
export const unreadRow = (key: string, label: string, why: string | null, press: string): SettingRow => (
  why === null ? { key, label, state: 'Not read yet' } : { key, label, state: UNREAD_STATE, tone: 'caution', note: why, control: { kind: 'button', press, args: {}, text: CHECK_AGAIN, name: `Check again: ${label}` } });

/** How the core begins the reason of a plugin that waits for another one. */
export const NEEDS = 'needs ';
/** The file of the settings is there and can't be read: then nobody knows what is switched on. The core says so of each service. */
export const settingsUnread = (s: Snapshot): boolean => !!live.pluginReasons(s)?.some((why) => why && !why.startsWith(NEEDS));

/** The switches of the settings' own file while it can't be read: what the core holds then is only the default. */
export const orUnread = (s: Snapshot, rows: SettingRow[]): SettingRow[] => (settingsUnread(s) ? rows.map(({ key, label, note, control, state, under }) => (
  control?.kind === 'switch' || state === 'On' || state === 'Off' ? { key, label, note, state: 'Switch not read' } : { key, label, note, control, state, under })) : rows);

/** Only a route of these goes out with a press: anything else in a catalogue is no route of a setting. */
export const isRoute = (route: PluginRoute | undefined): route is PluginRoute => !!route && /^\/api\/(setup|plugins|sessions)\/[\w.-]+(\/[\w.-]+)*$/.test(route.route) && !route.route.includes('..');
