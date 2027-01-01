import type { FlightAlert } from './state.ts';
import type { ToastText } from './useToast.ts';

/** The alerts that say little by their title alone: these are told with their own text under it. No other kind is. */
const WITH_TEXT: readonly FlightAlert['kind'][] = ['landing', 'topOfDescent', 'arrivalChanged', 'pilotMessage'];

/** What the page says of an alert: its title and, for the kinds above, its text, word for word as the Windows notification has them. */
export const alertToast = ({ kind, title, body }: FlightAlert): ToastText =>
  (WITH_TEXT.includes(kind) ? { title, body, icon: 'bell', lasting: true } : { title, body: '', icon: 'bell' });
