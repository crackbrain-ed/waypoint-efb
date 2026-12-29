// The look of the pages: the name, the theme, what is behind the page, how it moves. Every row is drawn from the setup as it was read;
// what a slider stands at before it is saved comes from the page.
import { UNREAD_STATE } from '../phrases.ts';
import type { PluginCatalogue, SetupView, Snapshot, WallpaperTint } from '../state.ts';
import { nameOf } from '../wire/names.ts';
import { plugins, setup } from '../wire/select.ts';
import { LEAST_SHOWN, MOST_SHOWN, plainNow, shownOf, showLimit, tintOf, TINTS, type Ends, type SkyNow, type Theme } from './behind.ts';
import { settingsUnread, switchRow, type RowPictures, type SettingRow, type Where } from './settings.ts';

const CHARTS = 'charts';
/** What the core takes for "no picture". */
export const SKY = 'none';
export const MOST_OWN = 6;
/** The rows whose value moves with the finger, and the one with the pictures. */
export const SHOW = 'look-show', SOLID = 'look-solid', PICTURES = 'look-pictures', THEME = 'look-theme';

export interface LookTold {
  s: Snapshot;
  view: SetupView;
  catalogue: PluginCatalogue | null;
  where: Where;
  /** The theme that is on, and the choice that is kept in this browser. */
  theme: Theme;
  choice: Theme | 'windows' | null;
  shipped: readonly { id: string; name: string; src: string }[];
  /** The addresses of the pilot's own small pictures, by id. Undefined: it is being read. Null: it can't be. */
  thumbs: Readonly<Record<string, string | null | undefined>>;
  /** The sky of now, which the first choice shows. Null: none is known, and it is the flat ground there too. */
  sky: SkyNow | null;
  /** The light of the chosen picture, null while it isn't known. */
  ends: Ends | null;
  /** Each part of the picture shows as much as a word on it allows, and the slider takes from all of it alike. Without it one strength has to do for the whole picture. */
  fades: boolean;
  draft: { show?: number; solid?: number };
  /** The picture that is being chosen or taken away, and whether a new one is being read. */
  busy: string | null;
  reading: boolean;
}

const ACCENTS: [WallpaperTint, string][] = [['theme', "The theme's"], ['blue', 'Blue'], ['green', 'Green'], ['amber', 'Amber'], ['violet', 'Violet']];
const swatchOf = (tint: WallpaperTint, theme: Theme) => (tint === 'theme' ? 'none' : `rgb(${TINTS[tint][theme].join(', ')})`);

function pictures({ view, where, shipped, thumbs, sky, busy, reading }: LookTold): RowPictures {
  const own = setup.ownPictures(view), full = own.length >= MOST_OWN, device = where !== 'pc';
  return {
    press: 'set.bg.pick', label: 'Behind the page', value: setup.picture(view) ?? SKY,
    options: [
      { id: SKY, name: 'Sky, by time of day', sky }, ...shipped.map(({ id, name, src }) => ({ id, name, src })),
      // Its own name is never shown: a file's name is the pilot's. An empty address is a picture that can't be read: its name stands there.
      ...own.map((id, i) => ({ id, name: `Your picture ${i + 1}`, ...(thumbs[id] === undefined ? { loading: true } : { src: thumbs[id] ?? '' }), removable: true })),
    ],
    ...(!device && (full ? { full: 'Six of six' } : { add: { text: reading ? 'Reading the picture.' : 'Add your own', press: 'set.wallpaper.add', busy: reading, disabled: busy !== null } })),
    remove: { text: 'Remove', press: 'set.wallpaper.remove' }, ...(busy !== null && { busy }),
    note: device ? 'Add your own pictures on the PC.' : full ? 'You have six pictures. Remove one to add another.' : undefined,
  };
}

const HARD = 'With more of it the words would be hard to read.';
/** What stands beside the slider: that the other theme shows more, or that this is where words end. Closed, it always says why. */
function limitNote(limit: number, { theme, ends, view }: LookTold): string | undefined {
  if (limit >= 30) return undefined;
  const other = theme === 'dark' ? 'light' : 'dark', more = showLimit(ends, other, tintOf(setup.tint(view), other));
  if (!ends || more <= limit) return HARD;
  const there = `This picture shows more in the ${other === 'light' ? 'Light' : 'Dark'} theme.`;
  return limit <= LEAST_SHOWN ? [HARD, there].join(' ') : there;
}

function behind(told: LookTold): SettingRow[] {
  const { s, view, theme, ends, draft, fades } = told, picture = setup.picture(view);
  if (picture === null) return [];
  const tint = setup.tint(view), limit = fades ? MOST_SHOWN : showLimit(ends, theme, tintOf(tint, theme)), own = setup.ownPictures(view).includes(picture), plain = setup.plainInFlight(view);
  // Under ten the core has no value for it: the picture is drawn at its limit, and there is nothing to choose.
  const closed = limit <= LEAST_SHOWN;
  return [
    { key: SHOW, label: 'Picture shows through', wide: true, wire: 'set.bg.show', note: limitNote(limit, told),
      control: { kind: 'slider', press: 'set.bg.show', args: {}, value: Math.min(limit, draft.show ?? shownOf(setup.strength(view), limit)), min: closed ? 0 : LEAST_SHOWN, max: limit, unit: '%', limit: 'set.bg.limit', closed } },
    { key: 'look-tint', label: 'Accent over the picture', wire: 'set.bg.tint',
      control: { kind: 'box', press: 'set.bg.tint', args: {}, value: tint, hint: 'Choose', options: ACCENTS.map(([id, text]) => ({ id, text, swatch: swatchOf(id, theme) })), close: 'Close', none: 'Nothing matches.' } },
    { key: SOLID, label: 'Boxes and lists, solid', wide: true, wire: 'set.bg.boxes', note: 'How little of the picture shows through the boxes.',
      control: { kind: 'slider', press: 'set.bg.boxes', args: {}, value: draft.solid ?? setup.panels(view), min: 70, max: 100, step: 5, unit: '%' } },
    { ...switchRow({ key: 'look-aircraft', label: 'My aircraft on the picture', note: own ? 'Your own pictures never carry an aircraft.' : undefined, on: setup.pictureAircraft(view), press: 'set.bg.aircraft' }), wire: 'set.bg.aircraft' },
    { ...switchRow({ key: 'look-skyonly', label: 'Only the sky in flight', note: plainNow(s, view) ? 'Only the sky now: your flight is between off blocks and on blocks.' : undefined, on: plain, press: 'set.bg.skyonly' }), wire: 'set.bg.skyonly' },
  ];
}

function charts({ view, catalogue }: LookTold): SettingRow {
  const plugin = catalogue && plugins.rows(catalogue).find((p) => p.id === CHARTS), off = !!plugin && (!!plugin.isOff || plugin.state === 'off'), name = nameOf(CHARTS), label = 'Show the Charts button', press = 'set.chartsButton';
  const row = switchRow({ key: 'look-charts', label, note: `Opens the route in ${name}, in your browser. Needs your own account there.`, on: !off && !!setup.charts(view), press });
  // Switched off with its plugin: what is saved here stays, and counts again with the plugin.
  return { ...row, wire: 'set.charts', ...(off && { still: true, note: `${name} is off in Plugins.`, links: [{ press: 'plg.toPlugins', args: { plugin: CHARTS }, text: 'Plugins', name: `Plugins: ${name}` }] }) };
}

/** While the settings' file can't be read, what the core holds is only the default: a row says that, and nothing can be changed. */
const unread = (s: Snapshot, rows: SettingRow[]): SettingRow[] => (settingsUnread(s) ? rows.map(({ key, label, control, pictures, ...row }) => (
  key === THEME || (!control && !pictures) ? { ...row, key, label, control } : { key, label, state: UNREAD_STATE })) : rows);

export function lookRows(told: LookTold): SettingRow[] {
  const { s, view, where, choice } = told, name = setup.callMe(view);
  const NAME = { key: 'look-name', label: 'What wayPoint calls you', wide: true, wire: 'set.name' };
  return unread(s, [
    // Only the program's own window on the PC is told the name.
    ...(where === 'pc' && name !== undefined ? [{ ...NAME, control: { kind: 'field' as const, press: 'set.name', args: {}, type: 'text' as const, value: name ?? '', hint: 'nothing', most: 20, text: 'Save', name: `Save: ${NAME.label}`, check: (typed: string) => ({ value: typed }) } }] : []),
    { key: THEME, label: 'Theme', wide: true, wire: 'set.theme', control: { kind: 'choice', press: 'set.theme', args: {}, value: choice ?? 'windows', options: [{ id: 'dark', text: 'Dark' }, { id: 'light', text: 'Light' }, { id: 'windows', text: 'As Windows' }] } },
    { key: 'look-behind', label: 'Behind the page' },
    { key: PICTURES, label: 'Behind the page', wire: 'set.bg.picture', pictures: pictures(told) },
    ...behind(told),
    { key: 'look-motion', label: 'Movement', note: "Less shows the same states without anything moving. Windows' own setting counts too.", wide: true, wire: 'set.motion', control: { kind: 'choice', press: 'set.look.motion', args: {}, value: setup.lessMotion(view) ? 'less' : 'full', options: [{ id: 'full', text: 'Full' }, { id: 'less', text: 'Less' }] } },
    { ...switchRow({ key: 'look-tips', label: 'Show tips', note: "The line under a page's name, and the explanations under the controls and in their lists.", on: setup.tips(view), press: 'set.look.tips' }), wire: 'set.tips' },
    charts(told),
  ]);
}
