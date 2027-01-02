// The presses of the other pages: Flows, Settings and the first start. Accounts and Plugins have their own file (plugins.ts). Those of the setup send the version the page
// showed with them: the core refuses a write over a setup it has since changed.
import {
  backupCalls, getAppChoices, notifyCalls, postAppBrowse, postAppSkip, postLeftOffSeen, postSetup, resetCalls, tabletCalls, type HistoryChoice, type SetupPost,
} from '../../answer.ts';
import { SITE } from '../../oldNames.ts';
import type { AppMoment, NotifyWhere, SetupView, WallpaperTint } from '../../state.ts';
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
  'flows.kind': { on: 'Box "Fly with"', does: 'which flow is looked at', who: 'all', kind: 'box' },
  'flows.network': { on: 'Choice "Network"', does: 'the same flow with the network, or without', who: 'all', kind: 'choice' },
  'flows.step.open': { on: 'The name of a step', does: 'open its rows, or close them', who: 'all' },
  'flows.switch': { ...ofSetup, on: 'Switch of a step', does: '"do it for me", on or off', kind: 'switch', send: ({ does, ...on }: On & { does: Does }) => turn(stepOf[does](), on) },
  'flows.disconnectAfter': { ...ofSetup, on: 'Box "Disconnect after parking"', does: 'when the client is disconnected after parking', kind: 'box', send: ({ version, value }: Typed) => postSetup(version, `${withRole('client')}/disconnect-after`, { value }) },
  'flows.move': { ...ofApps, on: 'Buttons earlier, later', does: 'the order of the apps', send: ({ version, ...move }: Shown & { scenario: string; id: string; up: boolean }) => postSetup(version, 'flows/move', move) },
  'flows.swap': { ...ofApps, on: 'Box "Weather app"', does: 'swap a tool', kind: 'box', send: ({ version, to }: Shown & { to: string }) => postSetup(version, 'flows/swap', { to }) },
  'flows.suggested': { ...ofApps, on: 'Button "Use the suggested order"', does: 'set the order back', send: ({ version }: Shown) => postSetup(version, 'flows/suggested') },
  'flows.app.open': { on: 'The name of an app', does: 'open its rows, or close them', who: 'all' },
  'flows.app.on': { ...ofApps, on: 'Switch of an app; an app added', does: 'use the app', kind: 'switch', send: ({ version, id, on }: On & { id: string }) => postSetup(version, 'apps/app', { id, on }) },
  'flows.app.moment': { ...ofApps, on: 'Box "When it starts"', does: 'when the app starts', kind: 'box', send: ({ version, id, moment }: Shown & { id: string; moment: AppMoment }) => postSetup(version, 'apps/app', { id, moment }) },
  'flows.app.close': { ...ofApps, on: 'Switch "Close it when MSFS closes" of an app', does: 'close the app afterwards', kind: 'switch', send: ({ version, id, close }: Shown & { id: string; close: boolean }) => postSetup(version, 'apps/app', { id, close }) },
  'flows.app.options': { ...ofApps, on: 'Field "Start options"', does: "the app's start options", kind: 'field', send: ({ version, id, options }: Shown & { id: string; options: string }) => postSetup(version, 'apps/app', { id, options }) },
  'flows.app.project': { ...ofApps, on: 'Field "Its project on GitHub"', does: "the app's project, asked about once a day; empty forgets it", kind: 'field', send: ({ version, id, project }: Shown & { id: string; project: string }) => postSetup(version, 'apps/project', { id, project }) },
  'flows.app.forget': { ...ofApps, on: '"Forget this app" at an added app, and its answer in the dialog', does: 'forget the app', send: ({ version, id }: Shown & { id: string }) => postSetup(version, 'apps/app', { id, forget: true }) },
  'flows.app.skip': { ...ofApps, on: '"Not this version" in the row "Version" of an app', does: 'say nothing more of this version', send: ({ id }: { id: string }) => postAppSkip(id) },
  'flows.app.page': { on: 'Link "Open {name}\'s page" under that row; "Open its project on GitHub" at an app with a project', does: "open the maker's page in the PC's browser", who: 'pc' },
  'flows.app.keep': { on: '"Keep it" in the dialog', does: 'close the dialog', who: 'pc' },
  'flows.scan': { ...ofApps, on: 'Button "Look again"', does: 'look for apps on this PC', works: 'act.scan', send: ({ version }: Shown) => postSetup(version, 'apps/scan') },
  'flows.add.open': { on: '"Add an app"; "Locate" at an app that is not found', does: 'open the dialog', who: 'pc' },
  'flows.add.tab': { on: 'Installed, Running now, Browse', does: 'where to look', who: 'pc' },
  'flows.add.close': { on: '"Cancel" in "Add an app"', does: 'close the dialog', who: 'pc' },
  'flows.add.list': { on: '"Add an app", a tab of it, "Check again"', does: 'the apps to choose from', who: 'pc', newest: true, each: ({ from }: { from: 'installed' | 'running' }) => from, send: ({ from }: { from: 'installed' | 'running' }) => getAppChoices(from) },
  'flows.add.browse': { on: '"Browse" in "Add an app"', does: "Windows' file window", who: 'pc', opens: 'yes', send: () => postAppBrowse() },
  'flows.startTool.start': { ...ofSetup, on: 'Switch "Start it" of a tool', does: 'start the tool', kind: 'switch', send: ({ version, id, start }: Shown & { id: string; start: boolean }) => postSetup(version, 'starting/tool', { id, start }) },
  'flows.startTool.close': { ...ofSetup, on: 'Switch "Close it when MSFS closes" of a tool', does: 'close the tool afterwards', kind: 'switch', send: ({ version, id, close }: Shown & { id: string; close: boolean }) => postSetup(version, 'closing/tool', { id, close }) },
  'flows.closing': { ...ofSetup, on: 'Switch "Close my apps when MSFS closes"', does: 'on or off', kind: 'switch', send: (on: On) => turn('closing', on) },
  'flows.closing.administrator': { ...ofApps, on: 'Switch "Also close apps that run as administrator"', does: 'on or off', kind: 'switch', send: (on: On) => turn('closing/administrator', on) },

  'set.window.onTop': { ...ofApps, on: 'Switch "Keep wayPoint on top"', does: 'on or off', kind: 'switch', send: ({ version, on }: On) => postSetup(version, 'window', { on }) },
  'set.window.keepAwake': { ...ofApps, on: 'Switch "Keep the PC awake during a flight"', does: 'on or off', kind: 'switch', send: ({ version, on }: On) => postSetup(version, 'window', { keepAwake: on }) },
  'set.window.closeToTray': { ...ofApps, on: 'Switch "Close to the tray"', does: 'on or off', kind: 'switch', send: ({ version, on }: On) => postSetup(version, 'window', { closeToTray: on }) },
  'set.window.startWithWindows': { ...ofApps, on: 'Switch "Start with Windows"', does: 'on or off', kind: 'switch', send: ({ version, on }: On) => postSetup(version, 'window', { startWithWindows: on }) },
  'set.notify': { ...ofSetup, on: 'Switches of Notifications', does: 'one kind, on or off', kind: 'switch', send: ({ version, which, on }: On & { which: Exclude<keyof SetupView['notifications'], 'sound' | 'where'> }) => postSetup(version, 'notifications', { [which]: on }) },
  'set.notify.sound': { ...ofApps, on: 'Switch "Sound"', does: 'on or off', kind: 'switch', send: (on: On) => turn('notifications/sound', on) },
  'set.notify.where': { ...ofApps, on: 'Box "Where"', does: 'where the notifications appear', kind: 'box', send: ({ version, where }: Shown & { where: NotifyWhere }) => postSetup(version, 'notifications/where', { where }) },
  'set.notify.test': { on: 'Button "Send" at "Send a test"', does: 'one notification with fixed words, where the choice says', who: 'pc', send: () => notifyCalls.test() },
  'set.appVersions': { ...ofApps, on: 'Switch "Tell me about newer versions of my apps"', does: 'on or off', kind: 'switch', send: (on: On) => turn('app-versions', on) },
  'set.name': { ...ofApps, on: 'Field "What wayPoint calls you", with Save', does: 'save the name', kind: 'field', send: ({ version, name }: Shown & { name: string }) => postSetup(version, 'name', { name }) },
  'set.bg.pick': { ...ofSetup, on: 'A thumbnail', does: 'the picture behind the page, or the sky', kind: 'choice', send: ({ version, picture }: Shown & { picture: string }) => postSetup(version, 'wallpaper', { picture }) },
  // Sent when the slider rests and when it is let go, so a second one may start while the first runs.
  'set.bg.show': { on: 'Slider "Picture shows through"', does: 'how strong the page lies over the picture', ...ofSetup, kind: 'slider', lastWaits: true, each: ({ strength }: Shown & { strength: number }) => String(strength), send: ({ version, strength }: Shown & { strength: number }) => postSetup(version, 'wallpaper', { strength }) },
  'set.bg.tint': { ...ofSetup, on: 'Box "Accent over the picture"', does: 'the tint', kind: 'box', send: ({ version, tint }: Shown & { tint: WallpaperTint }) => postSetup(version, 'wallpaper', { tint }) },
  'set.bg.boxes': { on: 'Slider "Boxes and lists, solid"', does: 'how solid the boxes are', ...ofSetup, kind: 'slider', lastWaits: true, each: ({ solid }: Shown & { solid: number }) => String(solid), send: ({ version, solid }: Shown & { solid: number }) => postSetup(version, 'wallpaper', { panelOpacity: solid }) },
  'set.bg.aircraft': { ...ofSetup, on: 'Switch "My aircraft on the picture"', does: 'show it', kind: 'switch', send: ({ version, on }: On) => postSetup(version, 'wallpaper', { showAircraft: on }) },
  'set.bg.skyonly': { ...ofSetup, on: 'Switch "Only the sky in flight"', does: 'no picture in flight', kind: 'switch', send: ({ version, on }: On) => postSetup(version, 'wallpaper', { plainInFlight: on }) },
  // The file is chosen in the browser that shows the page: no window of wayPoint opens on the PC.
  'set.wallpaper.add': { ...ofSetup, on: 'Tile "Add your own"', does: 'add an own picture', send: ({ version, picture, thumb }: Shown & { picture: Blob; thumb: Blob }) => postSetup(version, 'wallpapers/add', { picture, thumb }) },
  'set.wallpaper.remove': { ...ofSetup, on: '"Remove" on an own tile', does: 'remove an own picture', send: ({ version, id }: Shown & { id: string }) => postSetup(version, 'wallpapers/remove', { id }) },
  'set.look.tips': { ...ofSetup, on: 'Switch "Show tips"', does: 'on or off', kind: 'switch', send: ({ version, on }: On) => postSetup(version, 'wallpaper', { showTips: on }) },
  'set.look.motion': { ...ofSetup, on: 'Choice "Movement"', does: 'full or less', kind: 'choice', send: ({ version, less }: Shown & { less: boolean }) => postSetup(version, 'wallpaper', { reduceMotion: less }) },
  'set.theme': { on: 'Choice "Dark", "Light", "As Windows"', does: 'the theme; kept in the browser', who: 'all', kind: 'choice' },
  'set.chartsButton': { ...ofSetup, on: 'Switch "Show the Charts button"', does: 'on or off', kind: 'switch', send: (on: On) => turn('charts', on) },
  'more.figures': { ...ofSetup, on: 'Choice "Text", "Figures"', does: 'how the brief is shown', kind: 'choice', send: (on: On) => turn('briefing', on) },

  'set.pin.set': { on: 'PIN set or changed', does: 'save the PIN', who: 'pc', kind: 'field', send: ({ pin, current }: { pin: string; current?: string }, session: Session) => session.pin.set(pin, current) },
  'set.pin.remove': { on: 'PIN removed', does: 'take the PIN away', who: 'pc', send: ({ current }: { current: string }, session: Session) => session.pin.remove(current) },
  'set.pin.lockAfter': { on: 'Box "Lock after"', does: 'when the page locks', who: 'pc', kind: 'box', send: ({ minutes }: { minutes: number }, session: Session) => session.pin.setLockAfter(minutes) },
  'set.phone.on': { on: 'Switch "Open on my phone", and its address', does: 'the phone may open the page, or not', who: 'pc', kind: 'switch', send: ({ on, address }: { on: boolean; address?: string }, session: Session) => session.phone.set(on, address) },
  'set.phone.signOut': { on: '"Sign out devices"', does: 'every device asks for the PIN again', who: 'pc', send: (_: void, session: Session) => session.phone.signOut() },
  // The map has no window here. With a copy Windows' folder window opens first, so the tablet asks.
  'set.reset': { on: 'Reset, with its typed word', does: 'set wayPoint back', who: 'pc', opens: 'may', works: 'act.backup', send: ({ kind, word, copy }: { kind: 'settings' | 'everything'; word: string; copy: boolean }) => resetCalls.reset(kind, word, copy) },
  'set.backup.on': { on: "Switch of the logbook's backup", does: 'on or off', who: 'pc', kind: 'switch', send: ({ on }: { on: boolean }) => backupCalls.turn(on) },
  'set.backup.again': { on: 'Button "Make one again"', does: 'make a backup', who: 'pc', works: 'act.backup', send: () => backupCalls.again() },
  'set.backup.leave': { on: 'Link "Close"', does: 'close the notice', who: 'pc', send: () => backupCalls.leave() },
  'set.leftOff.show': { on: 'Link "Show the setting" at the line about a damaged settings file', does: 'go to the first one it names, and switch nothing on', who: 'pc' },
  'set.leftOff.close': { on: 'Link "Close" at that line', does: 'end it for this damage', who: 'pc', send: () => postLeftOffSeen() },
  'set.leftOff.list': { on: '"Which settings" at that line', does: 'open or close the list of them', who: 'all' },
  'set.backup.use': { on: 'Button "Use this backup"', does: 'put the backup in place', who: 'pc', works: 'act.backup', send: ({ at }: { at: string }) => backupCalls.use(at) },
  'set.backup.folder': { on: 'Link "Open the folder"', does: 'show the folder in Windows', who: 'pc', opens: 'yes', send: () => backupCalls.folder() },
  // Not in the map: the card "In the sim's tablet" of Settings.
  'set.tablet.add': { on: "Button \"Add\" of the sim's tablet", does: 'put wayPoint into the tablet', who: 'pc', send: () => tabletCalls.add() },
  'set.tablet.remove': { on: "Button \"Remove\" of the sim's tablet", does: 'take wayPoint out of the tablet', who: 'pc', send: () => tabletCalls.remove() },
  'set.tablet.folder': { on: 'Button that chooses the folder', does: "Windows' folder window", who: 'pc', opens: 'yes', send: () => tabletCalls.folder() },

  'first.stop': { on: 'A stop of the line that is behind', does: 'go back to it', who: 'all' },
  'first.next': { on: 'Button "Next" where nothing is to be saved', does: 'the next question', who: 'all' },
  'first.skip': { on: 'Link "Skip" at the name', does: 'the next question; nothing is saved', who: 'all' },
  'first.way': { on: 'Switch of a way to fly', does: 'pick it, or not; Next saves the picks', who: 'all', kind: 'switch' },
  'first.save.name': { ...ofApps, on: 'Next at "What should wayPoint call you?"', does: 'save the name', kind: 'field', send: ({ version, value }: Typed) => postSetup(version, 'name', { name: value }) },
  'first.save.scenarios': { ...ofSetup, on: 'Next at "How do you fly?"', does: 'save the ways to fly', kind: 'choice', send: ({ version, scenarios }: Shown & { scenarios: string[] }) => postSetup(version, 'scenarios', { scenarios }) },
  'first.save.tools': { ...ofSetup, on: 'Next at the found apps', does: 'save the ticks', kind: 'switch', send: ({ version, ticked }: Shown & { ticked: string[] }) => postSetup(version, 'tools', { ticked }) },
  'first.save.planner': { ...ofSetup, on: "Next at the planner's name", does: 'save it', kind: 'field', send: ({ version, value }: Typed) => postSetup(version, SITE.planner, { value, from: 'firstRun' }) },
  'first.save.network': { ...ofSetup, on: "Next at the network's ID", does: 'save it', kind: 'field', send: ({ version, value, history }: Typed & { history?: HistoryChoice }) => postSetup(version, SITE.network, { value, ...(history && { history }) }) },
  'first.save.airline': { ...ofSetup, on: "Next at the airline's site", does: 'save it', kind: 'field', send: ({ version, value }: Typed) => postSetup(version, 'airline', { value }) },
  'first.save.book': { ...ofSetup, on: 'Switch "Book for me"', does: 'on or off', kind: 'switch', send: (on: On) => turn('airline/window', on) },
  'first.done': { ...ofSetup, on: 'Button "Done", "Start a flight"', does: 'end the first start', send: ({ version, later }: Shown & { later: boolean }) => postSetup(version, 'done', { later }) },
} as const satisfies Record<string, PressRow>;
