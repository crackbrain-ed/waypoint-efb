// Where the notifications appear, and which there are. Each is on until the pilot switches it off: one the core does not name yet is on too.
import { READ_AGAIN, UNREAD_STATE } from '../phrases.ts';
import type { SetupView, Snapshot } from '../state.ts';
import { flightNotes, noteFoot, noteSettings } from '../tips.ts';
import { say } from '../wire/names.ts';
import type { notify as reader } from '../wire/select.ts';
import { notify, setup } from '../wire/select.ts';
import { orUnread, PC_ONLY, pcRow, saidOnce, settingsUnread, switchRow, type SettingRow, type Where } from './settings.ts';

type Kind = Exclude<keyof SetupView['notifications'], 'sound' | 'where'>;
/** The words of today, by the place of each in its list. A product's name comes from the catalogue. */
const first: Record<(typeof noteSettings)[number]['key'], [label: string, note: string]> = {
  needsYou: ['wayPoint needs you', "Something only you can do, such as signing in to your airline's site. Open wayPoint goes straight to it."],
  countdown: ['Countdown starting', 'Before wayPoint connects or starts something by itself. Stop is on the notification.'],
  flightDone: ['Flight done', 'The report was sent through {tracker}, with the landing rate and the air time.'],
  updates: ['Updates', 'A newer wayPoint is out.'],
};
const inFlight: Partial<Record<Kind, [label: string, note: string]>> = {
  atcAhead: ['ATC ahead', 'About 10 minutes before a sector with ATC online, and when you leave one.'],
  atcOnline: ['ATC online or offline', 'A station on the rest of your route or at your airports comes or goes.'],
  atcMessages: ['ATC messages me', 'A controller writes to you, names your callsign or sends a SELCAL.'],
  away: ["While I'm away", 'After Step away: before top of descent and before ATC.'],
  landing: ['Your landing', 'The landing rate and G, once you taxi in.'],
  topOfDescent: ['Top of descent', "5 minutes before the plan's top of descent."],
  arrivalChanged: ['Arrival changed', 'A new ATIS at your destination with another runway or QNH.'],
  standReady: ['Ready at the stand', 'Boarding and fuelling are done.'],
};
/** The one whose key has a product's name in it: it is the kind that has no words above. */
const lost: [label: string, note: string] = ['Connection to {network} lost', 'The connection ended during a flight and wayPoint did not end it.'];

const row = (view: SetupView, which: Kind, [label, note]: [string, string]): SettingRow => switchRow({
  key: `notify-${which}`, label: say(label), note: say(note), on: setup.notifications(view)?.[which] ?? true, press: 'set.notify', args: { which },
});

/** Windows' sound with all of them. The PC makes it, so only the PC changes it. */
const SOUND = { key: 'notify-sound', label: 'Sound' };
const soundRow = (view: SetupView, where: Where): SettingRow => (where === 'tablet' ? pcRow(SOUND.key, SOUND.label)
  : switchRow({ ...SOUND, note: "Off: notifications come without Windows' sound.", on: setup.notifications(view)?.sound ?? true, press: 'set.notify.sound', mayPress: where === 'pc' }));

/** What the core says of MSFS now, why it could not, and where the last test went. On the PC only. */
export interface Placed { sim: Parameters<typeof reader.sim>[0] | null; why: string | null; sent: Parameters<typeof reader.sent>[0] | null; sending: boolean }
const PLACES = [['automatic', 'Automatic'], ['windows', 'Windows'], ['sim', 'MSFS'], ['both', 'Both']] as const;
const SIM: Record<ReturnType<typeof reader.sim>, string> = {
  ready: 'MSFS: ready',
  settling: 'MSFS: ready in a few seconds',
  silent: "MSFS: wayPoint's app in the tablet is not answering",
  noFlight: 'MSFS: waiting for a flight',
  notRunning: 'MSFS: not running',
  cantTell: "MSFS: not known whether it can show one now",
  add: 'MSFS: add wayPoint to the tablet first',
  missing: 'MSFS: wayPoint is not in the tablet. Phone and tablet says why.',
  adds: 'MSFS: close MSFS once, wayPoint then adds its app',
  updates: 'MSFS: close MSFS once, wayPoint then replaces its app',
};
/** Windows' own settings hide them all; the core says the same of a test that went nowhere (NotifyRoutes.cs). */
const WINDOWS_OFF = "Windows doesn't show wayPoint's notifications. Turn them on in Windows Settings, System, Notifications.";
const WHERE = { key: 'notify-where', label: 'Where' }, TEST = 'Send a test';

function whereRow(s: Snapshot, view: SetupView, where: Where, { sim, why }: Placed): SettingRow {
  if (where === 'tablet') return pcRow(WHERE.key, WHERE.label);
  const value = setup.notifications(view)?.where ?? 'automatic', unread = settingsUnread(s);
  if (where === 'device') return { ...WHERE, state: unread ? UNREAD_STATE : PLACES.find(([id]) => id === value)?.[1], elsewhere: PC_ONLY };
  const now = sim && notify.sim(sim), said = why !== null ? SIM.cantTell : now ? SIM[now] : undefined;
  return {
    ...WHERE, wide: true, note: said && why === null && sim && notify.windowsOff(sim) ? `${said.replace(/\.$/, '')}. ${WINDOWS_OFF}` : said,
    ...(why !== null ? { links: [{ press: 'set.notify.read', args: {}, text: READ_AGAIN, name: `Read again: ${WHERE.label}` }] } : now === 'add' ? { links: [{ press: 'set.tablet.add', args: {}, text: 'Add to the tablet' }] } : {}),
    ...(unread ? { state: UNREAD_STATE } : { control: {
      kind: 'box', press: 'set.notify.where', args: {}, value, hint: 'Choose', explain: 'Automatic: in MSFS while MSFS is in front, else in Windows. Windows also shows what MSFS can\'t.',
      options: PLACES.map(([id, text]) => ({ id, text })), close: 'Close', none: 'Nothing matches.',
    } }),
  };
}
function testRow({ sent, sending }: Placed): SettingRow {
  const went = sent && notify.sent(sent), told = went && (went.windows && went.sim ? 'Sent to Windows and MSFS' : went.sim ? 'Sent to MSFS' : 'Sent to Windows');
  return {
    key: 'notify-test', label: TEST, note: sending ? 'Sending' : told ? (went?.windowsOff ? `${told}. ${WINDOWS_OFF}` : told) : 'It also comes while wayPoint is in front.',
    control: { kind: 'button', quiet: true, press: 'set.notify.test', args: {}, text: 'Send', name: TEST },
  };
}

export const SAMPLES = 'notify-samples';
const sample = (title: string, body: string, when: string, ...buttons: string[]) => ({ app: 'wayPoint', title: say(title), body: say(body), when, buttons, label: `Windows notification: ${say(title)}. ${say(body)}` });
/** As the core tells them (Notifications/Toasts.cs, and the ask in Plans/PlanFlow.cs): a test holds the words to it. */
export const samples = () => [
  sample('wayPoint needs you', 'Refresh {tracker}, your booking is ready. In {tracker} press refresh, so your booking shows.', '19:21', 'Open wayPoint'),
  sample('Connecting {client} in 10 s', 'XAMPLE1 goes on {network} unless you stop it.', '19:37', 'Stop', 'Open wayPoint'),
  sample('Flight done · XAMPLE1', 'Report sent through {tracker}. Landing 182 ft/min, air time 2 h 31 min.', '22:19', 'Open debrief'),
  sample('wayPoint 1.0.2 is out', 'Open wayPoint to update. Your flights and settings stay.', '09:05', 'Open wayPoint'),
];

export interface Notices { rows: SettingRow[]; flight: SettingRow[] }
export function notifyRows(s: Snapshot, view: SetupView, open: ReadonlySet<string>, where: Where, placed: Placed = { sim: null, why: null, sent: null, sending: false }): Notices {
  const opens = open.has(SAMPLES);
  return {
    rows: saidOnce([whereRow(s, view, where, placed), ...(where === 'pc' ? [testRow(placed)] : []), ...orUnread(s, [...noteSettings.map(({ key }) => row(view, key, first[key])), soundRow(view, where)])]),
    flight: [
      ...orUnread(s, [
        ...flightNotes.map(({ key }) => row(view, key, inFlight[key] ?? lost)),
        row(view, 'wrongAltimeter', ['Wrong altimeter setting', 'The altimeter should be on standard, or on the QNH of the airport, and is not.']),
      ]),
      {
        key: SAMPLES, label: 'How they look in Windows', control: { kind: 'button', press: 'set.notify.samples', args: {}, text: opens ? 'Close' : 'Show', name: `${opens ? 'Close' : 'Show'}: How they look in Windows`, opens },
        ...(opens && { under: [{ key: `${SAMPLES}-open`, label: '', samples: samples() }] }),
      },
      { key: 'notify-foot', label: '', text: noteFoot },
    ],
  };
}
