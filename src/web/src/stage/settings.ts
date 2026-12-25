// A row of the Settings page as data: what it says, its one control with the press of the maps it makes, and the rows that open under it.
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
  | { kind: 'field'; press: string; args: Record<string, unknown>; type: 'text' | 'number' | 'secret'; value: string; hint?: string; text: string; name: string; check: (typed: string) => Checked }
  | { kind: 'box'; press: string; args: Record<string, unknown>; value: string | null; hint: string; options: { id: string; text: string }[]; close: string; none: string };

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
  /** Nothing can be pressed in it now. */
  still?: boolean;
  control?: RowControl;
  /** The steps of "Where do I find it?", in place of a control. */
  steps?: { press: RowPress; list: string[]; cant: string; link: { url: string; words: string; page: PcPage } | null };
  under?: SettingRow[];
}

export const ON_THE_PC = 'Change this on the PC.';
export const NOT_READ = "Can't tell: not read again";

/** How the core begins the reason of a plugin that waits for another one. */
export const NEEDS = 'needs ';
/** The file of the settings is there and can't be read: then nobody knows what is switched on. The core says so of each service. */
export const settingsUnread = (s: Snapshot): boolean => !!live.pluginReasons(s)?.some((why) => why && !why.startsWith(NEEDS));

/** Only a route of these goes out with a press: anything else in a catalogue is no route of a setting. */
export const isRoute = (route: PluginRoute | undefined): route is PluginRoute => !!route && /^\/api\/(setup|plugins|sessions)\/[\w.-]+(\/[\w.-]+)*$/.test(route.route) && !route.route.includes('..');
