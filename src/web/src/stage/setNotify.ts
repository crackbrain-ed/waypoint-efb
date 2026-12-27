// Which notifications Windows shows. Each is on until the pilot switches it off: one the core does not name yet is on too.
import type { SetupView, Snapshot } from '../state.ts';
import { flightNotes, noteFoot, noteSettings } from '../tips.ts';
import { say } from '../wire/names.ts';
import { setup } from '../wire/select.ts';
import { orUnread, pcRow, saidOnce, switchRow, type SettingRow, type Where } from './settings.ts';

type Kind = Exclude<keyof SetupView['notifications'], 'sound'>;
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
export function notifyRows(s: Snapshot, view: SetupView, open: ReadonlySet<string>, where: Where): Notices {
  const opens = open.has(SAMPLES);
  return {
    rows: saidOnce(orUnread(s, [...noteSettings.map(({ key }) => row(view, key, first[key])), soundRow(view, where)])),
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
