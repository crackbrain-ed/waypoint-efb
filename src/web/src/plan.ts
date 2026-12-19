// Planned against actual, in words. There is no dash or minus: the direction is said.
import { formatTime } from './viewModel.ts';

const minutesBetween = (from: string, to: string) => Math.round((Date.parse(to) - Date.parse(from)) / 60000);

/** "on time", "4 min late" or "2 min early". */
export function delayText(actual: string, planned: string): string {
  const late = minutesBetween(planned, actual);
  return late === 0 ? 'on time' : `${Math.abs(late)} min ${late > 0 ? 'late' : 'early'}`;
}

/** How long until a planned time: minutes to go, or how far it is past. */
export function countdown(planned: string, now: string): { minutes: number; text: string } {
  const minutes = minutesBetween(now, planned);
  return { minutes, text: minutes >= 0 ? `in ${minutes} min` : `${-minutes} min late` };
}

/**
 * A countdown as it should read (design review 14): whole minutes while far, minutes and seconds in the last five, and
 * once the time has passed the minutes late. Seconds come from the core's clock, so they tick with each snapshot.
 */
export function ticking(planned: string, now: string): { late: boolean; text: string; unit: string } {
  const seconds = Math.round((Date.parse(planned) - Date.parse(now)) / 1000);
  if (seconds < 0) return { late: true, text: String(Math.max(1, Math.floor(-seconds / 60))), unit: 'min late' };
  if (seconds < 300) return { late: false, text: `${Math.floor(seconds / 60)}:${String(seconds % 60).padStart(2, '0')}`, unit: 'min' };
  return { late: false, text: String(Math.round(seconds / 60)), unit: 'min' };
}

export const planLine = (name: string, planned: string | null) => (planned ? `${name} ${formatTime(planned)}` : undefined);

/** The planned time and the delay, beside something that has happened. */
export function against(actual: string, planned: string | null): string | undefined {
  return planned ? `Plan ${formatTime(planned)}, ${delayText(actual, planned)}.` : undefined;
}

/** Why the sim's fuel is never shown as the aircraft's. */
export const FUEL_UNPROVEN = "wayPoint can't yet prove that the sim's fuel is the aircraft's own.";

/** An estimated time beside the planned one, in minutes: "2 min after the plan". */
export function beside(about: string, planned: string): string {
  const late = minutesBetween(planned, about);
  return late === 0 ? "on the plan's time" : `${Math.abs(late)} min ${late > 0 ? 'after' : 'before'} the plan`;
}
