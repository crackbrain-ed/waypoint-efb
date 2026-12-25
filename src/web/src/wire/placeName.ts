// The names of places in letters the typeface has. It lacks some letters of the Polish, Czech, Romanian, Turkish and other names. A name
// with such a letter is written whole in plain letters, as charts do: Lodz. Never in two typefaces.
/** What it draws of the letters and signs that names have. placeName.test.ts holds it to the file of the typeface. */
const DRAWN = /^[\x20-\x7e\u00a0-\u00ff\u0152\u0153\u0160\u0161\u0178\u2013\u2014\u2018-\u201e\u2026]*$/;
/** Letters that are no plain letter with a mark. */
const PLAIN: Record<string, string> = {
  ł: 'l', Ł: 'L', đ: 'd', Đ: 'D', ı: 'i', ə: 'e', Ə: 'E', ø: 'o', Ø: 'O', æ: 'ae', Æ: 'Ae', œ: 'oe', Œ: 'Oe', ß: 'ss', ð: 'd', Ð: 'D', þ: 'th', Þ: 'Th', ħ: 'h', Ħ: 'H', ŧ: 't', Ŧ: 'T', ŋ: 'n', Ŋ: 'N',
};
/** Fewer letters than this are no name. */
const LEAST = 3;

/** Every letter without its marks. One that has no plain form stays as it is. */
// The tablet's browser knows no \p{} in a pattern: the marks and the letters stand by their numbers.
export const plainLetters = (text: string): string => text.normalize('NFD').replace(/[\u0300-\u036f]/g, '').normalize('NFC').replace(/[^\x00-\x7f]/g, (c) => PLAIN[c] ?? c);

/** A name as it is drawn; null where nothing readable is left of it, and the code stands alone. */
export function placeName(name: string | null | undefined): string | null {
  const whole = name?.trim();
  if (!whole) return null;
  if (DRAWN.test(whole)) return whole.replace(/\s+/g, ' ');
  const left = [...plainLetters(whole)].filter((c) => DRAWN.test(c)).join('')
    .replace(/\(\s*\)|\[\s*\]/g, ' ').replace(/\s+/g, ' ').replace(/^[\s,;:/·-]+|[\s,;:/·-]+$/g, '');
  return (left.match(/[A-Za-z\u00c0-\u00ff\u0152\u0153\u0160\u0161\u0178]/g)?.length ?? 0) >= LEAST ? left : null;
}

/** An airport's city and name as one line, without saying the same twice; null when neither is known. */
export function placeLine(a: { name: string | null; city: string | null } | null | undefined): string | null {
  const name = placeName(a?.name), city = placeName(a?.city);
  if (name && city && name.toLowerCase().includes(city.toLowerCase())) return name;
  return [city, name].filter(Boolean).join(', ') || null;
}
/** The city alone, else the airport's name. */
export const townOf = (a: { name: string | null; city: string | null } | null | undefined): string | null => placeName(a?.city) ?? placeName(a?.name);

/** For a search: small, and without marks, so that the plain and the true spelling both find it. */
export const folded = (text: string): string => plainLetters(text).trim().toLowerCase();
