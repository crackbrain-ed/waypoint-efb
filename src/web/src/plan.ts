// Planned against actual, in words. There is no dash or minus: the direction is said.

const minutesBetween = (from: string, to: string) => Math.round((Date.parse(to) - Date.parse(from)) / 60000);

/** "on time", "4 min late" or "2 min early". */
export function delayText(actual: string, planned: string): string {
  const late = minutesBetween(planned, actual);
  return late === 0 ? 'on time' : `${Math.abs(late)} min ${late > 0 ? 'late' : 'early'}`;
}

/** Why the sim's fuel is never shown as the aircraft's. */
export const FUEL_UNPROVEN = "wayPoint can't yet prove that the sim's fuel is the aircraft's own.";

