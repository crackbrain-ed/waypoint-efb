// The presses of the other pages: Flows, Accounts, Plugins, Settings and the first start. Those of the setup send the version the page
// showed with them: the core refuses a write over a setup it has since changed.
import {
  backupCalls, getAppChoices, ownFolder, postAppBrowse, postPlugin, postSetup, postSignIn, resetCalls, tabletCalls, type HistoryChoice, type SetupPost,
} from '../../answer.ts';
import { KEY, SITE } from '../../oldNames.ts';
import type { AppMoment, PluginRoute, SessionSite, SetupView, WallpaperTint } from '../../state.ts';
import type { Session } from '../../session.ts';
import { withRole } from '../../tools.ts';
import type { PressRow } from '../rows.ts';

/** The setup as the page showed it. */
interface Shown { version: string }
interface On extends Shown { on: boolean }
interface Typed extends Shown { value: string }

/** The steps of the setup that take on or off. */
type OnStep = Extract<SetupPost, [string, { on: boolean }]>[0];
const turn = (step: OnStep, { version, on }: On) => postSetup(version, ...([step, { on }] as SetupPost));

/** What wayPoint does for the pilot. The client's and the tracker's steps are named by their plugin, which the catalogue tells. */
export type Does = 'plan' | 'book' | 'file' | 'connect' | 'tracker' | 'report' | 'start';
const stepOf: Record<Does, () => OnStep> = {
  plan: () => `${SITE.planner}/make`,
  book: () => 'airline/window',
  file: () => `${SITE.network}/window`,
  connect: () => `${withRole('client')}/connect` as OnStep,
  tracker: () => withRole('tracker') as OnStep,
  report: () => `${withRole('tracker')}/submit` as OnStep,
  start: () => 'starting',
};

/** A press of the setup: one at a time. */
const ofSetup = { who: 'all', with: 'setup' } as const;
const ofApps = { who: 'pc', with: 'setup' } as const;

export const pages = {
  'flows.switch': { ...ofSetup, on: 'Switch of a step', does: '"do it for me", on or off', kind: 'switch', send: ({ does, ...on }: On & { does: Does }) => turn(stepOf[does](), on), until: 'F1' },
  'flows.move': { ...ofApps, on: 'Buttons earlier, later', does: 'the order of the apps', send: ({ version, ...move }: Shown & { scenario: string; id: string; up: boolean }) => postSetup(version, 'flows/move', move), until: 'F1' },
  'flows.swap': { ...ofApps, on: 'Sheet "Swap"', does: 'swap a tool', kind: 'box', send: ({ version, to }: Shown & { to: string }) => postSetup(version, 'flows/swap', { to }), until: 'F1' },
  'flows.suggested': { ...ofApps, on: 'Button "Use the suggested order"', does: 'set the order back', send: ({ version }: Shown) => postSetup(version, 'flows/suggested'), until: 'F1' },
  'flows.app.on': { ...ofApps, on: 'Switch of an app; an app added', does: 'use the app', kind: 'switch', send: ({ version, id, on }: On & { id: string }) => postSetup(version, 'apps/app', { id, on }), until: 'F1' },
  'flows.app.moment': { ...ofApps, on: 'Box "When it starts"', does: 'when the app starts', kind: 'box', send: ({ version, id, moment }: Shown & { id: string; moment: AppMoment }) => postSetup(version, 'apps/app', { id, moment }), until: 'F1' },
  'flows.app.close': { ...ofApps, on: 'Switch "Close after the flight" of an app', does: 'close the app afterwards', kind: 'switch', send: ({ version, id, close }: Shown & { id: string; close: boolean }) => postSetup(version, 'apps/app', { id, close }), until: 'F1' },
  'flows.app.options': { ...ofApps, on: 'Field "Start options"', does: "the app's start options", kind: 'field', send: ({ version, id, options }: Shown & { id: string; options: string }) => postSetup(version, 'apps/app', { id, options }), until: 'F1' },
  'flows.app.forget': { ...ofApps, on: '"Remove" at an added app', does: 'forget the app', send: ({ version, id }: Shown & { id: string }) => postSetup(version, 'apps/app', { id, forget: true }), until: 'F1' },
  'flows.scan': { ...ofApps, on: 'Button "Look again"', does: 'look for apps on this PC', works: 'act.scan', send: ({ version }: Shown) => postSetup(version, 'apps/scan'), until: 'F1' },
  'flows.add.list': { on: '"Add an app"', does: 'the apps to choose from', who: 'pc', newest: true, each: ({ from }: { from: 'installed' | 'running' }) => from, send: ({ from }: { from: 'installed' | 'running' }) => getAppChoices(from), until: 'F1' },
  'flows.add.browse': { on: '"Browse" in "Add an app"', does: "Windows' file window", who: 'pc', opens: 'yes', send: () => postAppBrowse(), until: 'F1' },
  'flows.startTool.start': { ...ofSetup, on: 'Switch "Start it" of a tool', does: 'start the tool', kind: 'switch', send: ({ version, id, start }: Shown & { id: string; start: boolean }) => postSetup(version, 'starting/tool', { id, start }), until: 'F1' },
  'flows.startTool.close': { ...ofSetup, on: 'Switch "Close after the flight" of a tool', does: 'close the tool afterwards', kind: 'switch', send: ({ version, id, close }: Shown & { id: string; close: boolean }) => postSetup(version, 'closing/tool', { id, close }), until: 'F1' },
  'flows.closing': { ...ofSetup, on: 'Switch "Close my apps when MSFS closes"', does: 'on or off', kind: 'switch', send: (on: On) => turn('closing', on), until: 'F1' },

  'acct.save.planner': { ...ofSetup, on: "Field with Save: the planner's name", does: 'save it', kind: 'field', send: ({ version, value, from }: Typed & { from: 'firstRun' | 'connections' }) => postSetup(version, SITE.planner, { value, from }), until: 'F7' },
  'acct.save.network': { ...ofSetup, on: "Field with Save: the network's ID", does: 'save it', kind: 'field', send: ({ version, value }: Typed) => postSetup(version, SITE.network, { value }), until: 'F7' },
  'acct.save.airline': { ...ofSetup, on: "Field with Save: the airline's site", does: 'save it', kind: 'field', send: ({ version, value }: Typed) => postSetup(version, 'airline', { value }), until: 'F7' },
  'acct.skip.planner': { ...ofSetup, on: "Link \"Skip\" at the planner's name", does: 'leave it out', send: ({ version }: Shown) => postSetup(version, `${SITE.planner}/skip`), until: 'F7' },
  'acct.skip.network': { ...ofSetup, on: "Link \"Skip\" at the network's ID", does: 'leave it out', send: ({ version }: Shown) => postSetup(version, `${SITE.network}/skip`), until: 'F7' },
  'acct.skip.airline': { ...ofSetup, on: "Link \"Skip\" at the airline's site", does: 'leave it out', send: ({ version }: Shown) => postSetup(version, 'airline/skip'), until: 'F7' },
  'acct.browser': { ...ofSetup, on: "Switch at the planner's account", does: "the planner's page in the pilot's own browser", kind: 'switch', send: (on: On) => turn(`${SITE.planner}/browser`, on), until: 'F7' },
  // The map names the routes of "do it for me" here, which are flows.switch. A site is signed in to by the sessions' own press, open to a
  // device as on the first screen. The core has no sign-out.
  'acct.sign': { on: '"Sign in" at an account', does: "show the site's sign-in", who: 'all', opens: 'yes', snapshot: true, send: ({ site }: { site: SessionSite }) => postSignIn(site), until: 'F7' },
  'acct.key.save': { ...ofApps, on: '"Add key" of the real flights', does: 'save the key; it never comes back', kind: 'field', send: ({ version, key }: Shown & { key: string }) => postSetup(version, KEY.save, { token: key }), until: 'F7' },
  'acct.key.remove': { ...ofApps, on: '"Remove" at the key', does: 'take the key away', send: ({ version }: Shown) => postSetup(version, `${KEY.save}/remove`), until: 'F7' },
  'acct.key.usage': { ...ofSetup, on: '"Read again" at the usage', does: 'read what was used', send: ({ version }: Shown) => postSetup(version, KEY.usage), until: 'F7' },
  'acct.key.limit': { ...ofSetup, on: 'Field of the monthly limit', does: 'save the limit', kind: 'field', send: ({ version, ceiling }: Shown & { ceiling: number }) => postSetup(version, KEY.ceiling, { ceiling }), until: 'F7' },

  'plg.use.app': {
    on: "Switch of an app's row", does: 'wayPoint may use the apps that are ticked', who: 'pc', with: 'setup', kind: 'switch', pageOnly: 'The Plugins page draws no switch on a device, for any plugin.',
    send: ({ version, ticked }: Shown & { ticked: string[] }) => postSetup(version, 'tools', { ticked }), until: 'F7',
  },
  // Route and body are the row's own, as the core gave them: today for the pilot's aircraft profiles, with C11 for every plugin but an app.
  'plg.use.plugin': {
    on: "Switch of a plugin's row", does: 'wayPoint may use it, or not', who: 'pc', with: 'setup', kind: 'switch',
    send: ({ use: { route, with: more, field }, on }: { use: PluginRoute; on: boolean }) => postPlugin(route, { ...more, [field ?? 'value']: on }), until: 'F7',
  },
  // Not in the map: the press beside the pilot's own aircraft profiles, a plugin's setting that opens a window.
  'plg.folder': { on: '"Open the folder" of the aircraft profiles', does: "show the folder in Windows", who: 'pc', opens: 'yes', send: () => postPlugin(ownFolder, { key: 'open' }), until: 'F7' },
  'plg.toAccount': { on: 'The state of a row that is not set up', does: 'open Accounts at that row', who: 'all', until: 'F7' },
  'plg.toPlugins': { on: '"plugin off" anywhere', does: 'open Plugins at that row', who: 'all', until: 'F7' },

  'set.window.onTop': { ...ofApps, on: 'Switch "Keep wayPoint on top"', does: 'on or off', kind: 'switch', send: ({ version, on }: On) => postSetup(version, 'window', { on }), until: 'F3' },
  'set.window.keepAwake': { ...ofApps, on: 'Switch "Keep the PC awake during a flight"', does: 'on or off', kind: 'switch', send: ({ version, on }: On) => postSetup(version, 'window', { keepAwake: on }), until: 'F3' },
  'set.notify': { ...ofSetup, on: 'Switches of Notifications', does: 'one kind, on or off', kind: 'switch', send: ({ version, which, on }: On & { which: keyof SetupView['notifications'] }) => postSetup(version, 'notifications', { [which]: on }), until: 'F3' },
  'set.name': { ...ofApps, on: 'Field "What wayPoint calls you", with Save', does: 'save the name', kind: 'field', send: ({ version, name }: Shown & { name: string }) => postSetup(version, 'name', { name }), until: 'F6' },
  'set.bg.pick': { ...ofSetup, on: 'A thumbnail', does: 'the picture behind the page, or the sky', kind: 'choice', send: ({ version, picture }: Shown & { picture: string }) => postSetup(version, 'wallpaper', { picture }), until: 'F6' },
  // Sent when the slider rests and when it is let go, so a second one may start while the first runs.
  'set.bg.show': { on: 'Slider "Picture shows through"', does: 'how strong the page lies over the picture', ...ofSetup, kind: 'slider', lastWaits: true, each: ({ strength }: Shown & { strength: number }) => String(strength), send: ({ version, strength }: Shown & { strength: number }) => postSetup(version, 'wallpaper', { strength }), until: 'F6' },
  'set.bg.tint': { ...ofSetup, on: 'Box "Accent over the picture"', does: 'the tint', kind: 'box', send: ({ version, tint }: Shown & { tint: WallpaperTint }) => postSetup(version, 'wallpaper', { tint }), until: 'F6' },
  'set.bg.boxes': { on: 'Slider "Boxes and lists, solid"', does: 'how solid the boxes are', ...ofSetup, kind: 'slider', lastWaits: true, each: ({ solid }: Shown & { solid: number }) => String(solid), send: ({ version, solid }: Shown & { solid: number }) => postSetup(version, 'wallpaper', { panelOpacity: solid }), until: 'F6' },
  'set.bg.aircraft': { ...ofSetup, on: 'Switch "My aircraft on the picture"', does: 'show it', kind: 'switch', send: ({ version, on }: On) => postSetup(version, 'wallpaper', { showAircraft: on }), until: 'F6' },
  'set.bg.skyonly': { ...ofSetup, on: 'Switch "Only the sky in flight"', does: 'no picture in flight', kind: 'switch', send: ({ version, on }: On) => postSetup(version, 'wallpaper', { plainInFlight: on }), until: 'F6' },
  // The file is chosen in the browser that shows the page: no window of wayPoint opens on the PC.
  'set.wallpaper.add': { ...ofSetup, on: 'Tile "Add your own"', does: 'add an own picture', send: ({ version, picture, thumb }: Shown & { picture: Blob; thumb: Blob }) => postSetup(version, 'wallpapers/add', { picture, thumb }), until: 'F6' },
  'set.wallpaper.remove': { ...ofSetup, on: '"Remove" on an own tile', does: 'remove an own picture', send: ({ version, id }: Shown & { id: string }) => postSetup(version, 'wallpapers/remove', { id }), until: 'F6' },
  'set.look.tips': { ...ofSetup, on: 'Switch "Show tips"', does: 'on or off', kind: 'switch', send: ({ version, on }: On) => postSetup(version, 'wallpaper', { showTips: on }), until: 'F6' },
  'set.look.motion': { ...ofSetup, on: 'Choice "Movement"', does: 'full or less', kind: 'choice', send: ({ version, less }: Shown & { less: boolean }) => postSetup(version, 'wallpaper', { reduceMotion: less }), until: 'F6' },
  'set.theme': { on: 'Choice "Dark", "Light", "As Windows"', does: 'the theme; kept in the browser', who: 'all', kind: 'choice', until: 'F6' },
  'set.chartsButton': { ...ofSetup, on: 'Switch "Show the Charts button"', does: 'on or off', kind: 'switch', send: (on: On) => turn('charts', on), until: 'F6' },
  'more.figures': { ...ofSetup, on: 'Choice "Text", "Figures"', does: 'how the brief is shown', kind: 'choice', send: (on: On) => turn('briefing', on), until: 'E11a' },

  'set.pin.set': { on: 'PIN set or changed', does: 'save the PIN', who: 'pc', kind: 'field', send: ({ pin, current }: { pin: string; current?: string }, session: Session) => session.pin.set(pin, current), until: 'F3' },
  'set.pin.remove': { on: 'PIN removed', does: 'take the PIN away', who: 'pc', send: ({ current }: { current: string }, session: Session) => session.pin.remove(current), until: 'F3' },
  'set.pin.lockAfter': { on: 'Box "Lock after"', does: 'when the page locks', who: 'pc', kind: 'box', send: ({ minutes }: { minutes: number }, session: Session) => session.pin.setLockAfter(minutes), until: 'F3' },
  'set.phone.on': { on: 'Switch "Open on my phone", and its address', does: 'the phone may open the page, or not', who: 'pc', kind: 'switch', send: ({ on, address }: { on: boolean; address?: string }, session: Session) => session.phone.set(on, address), until: 'F3' },
  'set.phone.signOut': { on: '"Sign out devices"', does: 'every device asks for the PIN again', who: 'pc', send: (_: void, session: Session) => session.phone.signOut(), until: 'F3' },
  // The map has no window here. With a copy Windows' folder window opens first, so the tablet asks.
  'set.reset': { on: 'Reset, with its typed word', does: 'set wayPoint back', who: 'pc', opens: 'may', works: 'act.backup', send: ({ kind, word, copy }: { kind: 'settings' | 'everything'; word: string; copy: boolean }) => resetCalls.reset(kind, word, copy), until: 'F3' },
  'set.backup.on': { on: "Switch of the logbook's backup", does: 'on or off', who: 'pc', kind: 'switch', send: ({ on }: { on: boolean }) => backupCalls.turn(on), until: 'F3' },
  'set.backup.again': { on: 'Button "Make one again"', does: 'make a backup', who: 'pc', works: 'act.backup', send: () => backupCalls.again(), until: 'F3' },
  'set.backup.leave': { on: 'Link "Leave it"', does: 'close the notice', who: 'pc', send: () => backupCalls.leave(), until: 'F3' },
  'set.backup.use': { on: 'Button "Use this backup"', does: 'put the backup in place', who: 'pc', works: 'act.backup', send: ({ at }: { at: string }) => backupCalls.use(at), until: 'F3' },
  'set.backup.folder': { on: 'Link "Open the folder"', does: 'show the folder in Windows', who: 'pc', opens: 'yes', send: () => backupCalls.folder(), until: 'F3' },
  // Not in the map: the card "In the sim's tablet" of Settings.
  'set.tablet.add': { on: "Button \"Add\" of the sim's tablet", does: 'put wayPoint into the tablet', who: 'pc', send: () => tabletCalls.add(), until: 'F3' },
  'set.tablet.remove': { on: "Button \"Remove\" of the sim's tablet", does: 'take wayPoint out of the tablet', who: 'pc', send: () => tabletCalls.remove(), until: 'F3' },
  'set.tablet.folder': { on: 'Button that chooses the folder', does: "Windows' folder window", who: 'pc', opens: 'yes', send: () => tabletCalls.folder(), until: 'F3' },

  'hist.question.change': {
    on: 'Dialog "You have imported" history: Keep it, Remove it', does: 'answer with the change of the ID', who: 'pc', with: 'setup', pageOnly: 'The history is taken away on the PC only.',
    send: ({ version, value, history }: Typed & { history: HistoryChoice }) => postSetup(version, SITE.network, { value, history }), until: 'F7',
  },
  'hist.question.skip': {
    on: 'The same dialog, with the ID left out', does: 'answer with the ID taken away', who: 'pc', with: 'setup', pageOnly: 'The history is taken away on the PC only.',
    send: ({ version, history }: Shown & { history: HistoryChoice }) => postSetup(version, `${SITE.network}/skip`, { history }), until: 'F7',
  },

  'first.save.scenarios': { ...ofSetup, on: 'Next at "How do you fly?"', does: 'save the ways to fly', kind: 'choice', send: ({ version, scenarios }: Shown & { scenarios: string[] }) => postSetup(version, 'scenarios', { scenarios }), until: 'F4' },
  'first.save.tools': { ...ofSetup, on: 'Next at the found apps', does: 'save the ticks', kind: 'switch', send: ({ version, ticked }: Shown & { ticked: string[] }) => postSetup(version, 'tools', { ticked }), until: 'F4' },
  'first.save.planner': { ...ofSetup, on: "Next at the planner's name", does: 'save it', kind: 'field', send: ({ version, value }: Typed) => postSetup(version, SITE.planner, { value, from: 'firstRun' }), until: 'F4' },
  'first.save.network': { ...ofSetup, on: "Next at the network's ID", does: 'save it', kind: 'field', send: ({ version, value }: Typed) => postSetup(version, SITE.network, { value }), until: 'F4' },
  'first.save.airline': { ...ofSetup, on: "Next at the airline's site", does: 'save it', kind: 'field', send: ({ version, value }: Typed) => postSetup(version, 'airline', { value }), until: 'F4' },
  'first.save.book': { ...ofSetup, on: 'Switch "Book for me"', does: 'on or off', kind: 'switch', send: (on: On) => turn('airline/window', on), until: 'F4' },
  'first.done': { ...ofSetup, on: 'Button "Done", "Start a flight"', does: 'end the first start', send: ({ version, later }: Shown & { later: boolean }) => postSetup(version, 'done', { later }), until: 'F4' },
} as const satisfies Record<string, PressRow>;
