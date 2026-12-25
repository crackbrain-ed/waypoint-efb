// The pilot's own time, behind the clock of the head: the one place where the time zone of this device counts. The core tells none.
const weekdays = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
const months = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];

export const zoneHere = (): string => Intl.DateTimeFormat().resolvedOptions().timeZone;

/** The time and the date in a zone, and how far its clock is from UTC at that moment: "11:24", "Saturday 10 January", "UTC+1". */
export function yourTime(iso: string, timeZone: string): { time: string; date: string; offset: string } {
  const found = Object.fromEntries(new Intl.DateTimeFormat('en-US', {
    timeZone, year: 'numeric', month: 'numeric', day: 'numeric', hour: '2-digit', minute: '2-digit', hourCycle: 'h23',
  }).formatToParts(new Date(iso)).map((p) => [p.type, p.value]));
  // What the clock there shows, as if it were UTC: beside the real minute that is the offset.
  const shown = new Date(Date.UTC(+found.year, +found.month - 1, +found.day, +found.hour, +found.minute)), minutes = Math.round((+shown - Math.floor(Date.parse(iso) / 60000) * 60000) / 60000);
  const size = Math.abs(minutes), rest = size % 60, by = minutes ? `${minutes < 0 ? '-' : '+'}${Math.floor(size / 60)}${rest ? `:${String(rest).padStart(2, '0')}` : ''}` : '';
  return { time: `${found.hour}:${found.minute}`, date: `${weekdays[shown.getUTCDay()]} ${shown.getUTCDate()} ${months[shown.getUTCMonth()]}`, offset: `UTC${by}` };
}
