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
