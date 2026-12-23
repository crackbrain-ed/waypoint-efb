import type { SetupPost } from '../answer.ts';
import type { SetupView } from '../state.ts';
import { OFF_NETWORK } from '../oldNames.ts';
import { flightNotes, noteFoot, noteSettings } from '../tips.ts';
import { Icon } from './Icon.tsx';
import { Mark } from './Mark.tsx';
import { SwitchRow } from './Rows.tsx';

const icons = {
  needsYou: 'hand', countdown: 'clock', flightDone: 'check', updates: 'refresh',
  atcAhead: 'route', atcOnline: 'users', atcMessages: 'radio', [OFF_NETWORK]: 'plug', away: 'coffee',
} as const;

/** How the first group looks in Windows (content-guide §29). Windows draws the real ones; these only show the words. */
const samples = [
  { title: 'wayPoint needs you', body: 'Import the plan in your aircraft. Loading fuel waits for it.', when: '19:21', buttons: ['Open wayPoint'] },
  { title: 'Connecting vPilot in 10 s', body: 'WPT101 goes on VATSIM unless you stop it.', when: '19:37', buttons: ['Stop', 'Open wayPoint'] },
  { title: 'Flight done · WPT101', body: 'Report sent through Pegasus. Landing 182 ft/min, flight time 2 h 31 min.', when: '22:19', buttons: ['Open debrief'] },
  { title: 'wayPoint 1.0.2 is ready', body: 'Restart wayPoint to update. Your flights and settings stay.', when: '09:05', buttons: ['Open wayPoint'] },
];

/** Settings › Notifications: one switch for each Windows notification, all on at first. */
export function NotificationsCard({ view, busy, post }: {
  view: SetupView; busy: boolean; post: (...what: SetupPost) => Promise<SetupView | null>;
}) {
  const on = view.notifications ?? { needsYou: true, countdown: true, flightDone: true };
  const row = ({ key, title, help }: (typeof noteSettings | typeof flightNotes)[number]) => (
    <SwitchRow key={key} icon={icons[key]} title={title} note={help} on={on[key] ?? true} busy={busy}
      toggle={(next) => void post('notifications', { [key]: next })} />
  );
  return (
    <>
      <section className="wp-card wp-card--compact" aria-label="Notifications">
        <h2 className="wp-card__title">Notifications</h2>
        {noteSettings.map(row)}
        <h3 className="wp-booking__label">In flight</h3>
        {flightNotes.map(row)}
        <p className="wp-setting__help">{noteFoot}</p>
      </section>
      <section className="wp-card wp-card--compact" aria-label="How they look in Windows">
        <h2 className="wp-card__title">How they look in Windows</h2>
        <div className="wp-win-toasts">
          {samples.map((s) => (
            <div className="wp-win-toast" role="img" key={s.title} aria-label={`Windows notification: ${s.title}. ${s.body}`}>
              <div className="wp-win-toast__head"><Mark />wayPoint<span className="wp-win-toast__when">{s.when}</span><Icon name="x" /></div>
              <p className="wp-win-toast__title">{s.title}</p>
              <p className="wp-win-toast__body">{s.body}</p>
              <div className="wp-win-toast__actions">
                {s.buttons.map((b, i) => (
                  <span key={b} className={i === s.buttons.length - 1 ? 'wp-win-toast__button wp-win-toast__button--primary' : 'wp-win-toast__button'}>{b}</span>
                ))}
              </div>
            </div>
          ))}
        </div>
      </section>
    </>
  );
}
