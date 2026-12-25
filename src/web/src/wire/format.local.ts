// The pilot's own time, behind the clock of the head: the one place where the time zone of this device counts. The core tells none.
const weekdays = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
const months = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];
const two = (n: number) => String(n).padStart(2, '0');

/** The time and the date on this device, and how far its clock is from UTC at that moment: "11:24", "Saturday 10 January", "UTC+1". */
export function yourTime(iso: string): { time: string; date: string; offset: string } {
  const here = new Date(iso), minutes = -here.getTimezoneOffset(), size = Math.abs(minutes), rest = size % 60;
  const by = minutes ? `${minutes < 0 ? '-' : '+'}${Math.floor(size / 60)}${rest ? `:${two(rest)}` : ''}` : '';
  return { time: `${two(here.getHours())}:${two(here.getMinutes())}`, date: `${weekdays[here.getDay()]} ${here.getDate()} ${months[here.getMonth()]}`, offset: `UTC${by}` };
}
