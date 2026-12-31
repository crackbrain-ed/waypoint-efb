// Dates, times and numbers in words: the one file that does it. Times are UTC with a Z, numbers have a comma.
// A page's own forms stand beside it, in a file of their own.

const months = ['Jan', 'Feb', 'Mar', 'Apr', 'May', 'Jun', 'Jul', 'Aug', 'Sep', 'Oct', 'Nov', 'Dec'];

export function formatTime(iso: string): string {
  return `${new Date(iso).toISOString().slice(11, 16)}Z`;
}

export function formatAge(at: string, now: string): string {
  const seconds = Math.max(0, Math.floor((Date.parse(now) - Date.parse(at)) / 1000));
  if (seconds < 60) return 'just now';
  if (seconds < 3600) return `${Math.floor(seconds / 60)} min ago`;
  if (seconds < 86400) return `${Math.floor(seconds / 3600)} h ago`;
  const date = new Date(at);
  return `${date.getUTCDate()} ${months[date.getUTCMonth()]}, ${formatTime(at)}`;
}

const weekdays = ['Sunday', 'Monday', 'Tuesday', 'Wednesday', 'Thursday', 'Friday', 'Saturday'];
const longMonths = ['January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December'];

function parts(iso: string, timeZone: string): { day: number; month: number; weekday: number; time: string } {
  const found = Object.fromEntries(new Intl.DateTimeFormat('en-US', {
    timeZone, year: 'numeric', month: 'numeric', day: 'numeric', hour: '2-digit', minute: '2-digit', hourCycle: 'h23',
  }).formatToParts(new Date(iso)).map((p) => [p.type, p.value]));
  const [year, month, day] = [Number(found.year), Number(found.month) - 1, Number(found.day)];
  return { day, month, weekday: new Date(Date.UTC(year, month, day)).getUTCDay(), time: `${found.hour}:${found.minute}` };
}

/** "Monday 14 December", in UTC. */
export function longDate(iso: string): string {
  const d = parts(iso, 'UTC');
  return `${weekdays[d.weekday]} ${d.day} ${longMonths[d.month]}`;
}

/** "14 Dec", in UTC. */
export function shortDate(iso: string): string {
  const d = parts(iso, 'UTC');
  return `${d.day} ${months[d.month]}`;
}

/** An angle's size to one decimal, without a sign: the direction is said in words. */
export const angleText = (degrees: number) => Math.abs(degrees).toFixed(1);

export function formatNumber(value: number): string {
  return Math.abs(Math.round(value)).toLocaleString('en-US');
}

const KG_PER_LB = 0.45359237;

/** Every weight comes in kilograms and is compared in them. `pounds`: the plan of its flight was made in pounds, so it is shown in them. */
export const inPlanUnit = (kg: number, pounds: boolean | null | undefined): number => (pounds ? kg / KG_PER_LB : kg);

export const weight = (kg: number, pounds: boolean | null | undefined) => ({ text: formatNumber(inPlanUnit(kg, pounds)), unit: pounds ? 'lb' : 'kg' });

export function weightText(kg: number, pounds: boolean | null | undefined): string {
  const { text, unit } = weight(kg, pounds);
  return `${text} ${unit}`;
}

/** Flight level from pressure altitude at or above 18,000 ft, else feet. No minus sign. */
export function altitudeText(pressure: number | null, altitude: number | null): { text: string; unit: string } | null {
  if (pressure !== null && pressure >= 18000) return { text: `FL${String(Math.round(pressure / 100)).padStart(3, '0')}`, unit: '' };
  if (altitude === null) return null;
  return { text: formatNumber(altitude), unit: Math.round(altitude) < 0 ? 'ft below sea level' : 'ft' };
}

/** The direction is in words: there is no sign. */
export function verticalSpeedText(fpm: number): { word: 'Climbing' | 'Descending' | 'Level'; text: string; unit: string } {
  if (Math.abs(fpm) < 100) return { word: 'Level', text: '', unit: '' };
  return { word: fpm > 0 ? 'Climbing' : 'Descending', text: formatNumber(Math.round(fpm / 100) * 100), unit: 'ft/min' };
}

export function degreesText(value: number): string {
  return `${String(((Math.round(value) % 360) + 360) % 360 || 360).padStart(3, '0')}°`;
}

export function windText(from: number, speed: number): string {
  return `${degreesText(from)} ${formatNumber(speed)} kt`;
}

/** "42 min", or "1 h 05 min" as two parts. */
export function durationParts(ms: number): { text: string; unit: string }[] {
  const minutes = Math.max(0, Math.floor(ms / 60000));
  if (minutes < 60) return [{ text: String(minutes), unit: 'min' }];
  return [{ text: String(Math.floor(minutes / 60)), unit: 'h' }, { text: String(minutes % 60).padStart(2, '0'), unit: 'min' }];
}

export const durationText = (ms: number) => durationParts(ms).map((p) => `${p.text} ${p.unit}`).join(' ');
/** An estimate: "in about 12 min". */
export const inAbout = (minutes: number): string => (minutes < 1 ? 'in under 1 min' : `in about ${durationText(minutes * 60000)}`);

/** Under a minute the word stands alone: nothing counts up in seconds. */
export const staleWords = (word: string, seconds: number) => (seconds < 60 ? word : `${word}, ${durationText(seconds * 1000)}`);

/** Degrees and minutes to one decimal, hemisphere first. */
export function positionText(latitude: number, longitude: number): string {
  const part = (value: number, hemispheres: string, width: number) => {
    const tenths = Math.round(Math.abs(value) * 600);
    const degrees = String(Math.floor(tenths / 600)).padStart(width, '0');
    return `${hemispheres[value < 0 ? 1 : 0]}${degrees}°${((tenths % 600) / 10).toFixed(1).padStart(4, '0')}′`;
  };
  return `${part(latitude, 'NS', 2)} ${part(longitude, 'EW', 3)}`;
}

/** The short sign of a value that can't be read. Why stands beside it: never this alone. */
export const NOT_KNOWN = 'not known';
