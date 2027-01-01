// Which scenes scripts/align.mjs plays: those named, one part of them all, or all.
import { partOf, share } from '../../../tools/tests/run.mjs';

/** Scenes that are not held, each with its reason. */
export const LATER = { 'start-picture': 'the picture while the program starts, without a page', words: 'the texts of the guide side by side, without a page' };
const later = (name) => LATER[name] ?? (/^(themes|weather)\//.test(name) ? 'drawn from a page scene that is held itself' : null);

/** What a scene costs beside its views, counted in views: stages is also held still over a flight. */
const MORE = { stages: 10 };

const USED = 'node scripts/align.mjs [<scene> ...] [--only <scene>,<scene>] [--part 1/6] [--list]';

/** The words behind the command; one that is not known ends the run, as it would play something else than was meant. */
export function wordsOf(argv) {
  const words = [...argv], names = [], how = { part: partOf(), listed: false };
  while (words.length) {
    const word = words.shift();
    if (word === '--list') how.listed = true;
    else if (word === '--only' && /^[^-]/.test(words[0] ?? '')) names.push(...words.shift().split(','));
    else if (word === '--part' && words.length && partOf(words[0])) how.part = partOf(words.shift());
    else if (/^[^-]/.test(word)) names.push(word);
    else throw new Error(`not understood: ${word || 'an empty word'}. ${USED}`);
  }
  if (names.length && how.part.of > 1) throw new Error(`a part is of all scenes, not of those named. ${USED}`);
  return { ...how, only: names.length ? names : null };
}

/** The names to play. `scenes` holds each page scene with its views. */
export function chosen(scenes, { only, part, listed }) {
  const missing = (only ?? []).filter((name) => !scenes.some((s) => s.name === name));
  if (missing.length) throw new Error(`no such page: ${missing.join(', ')}. There are ${scenes.map((s) => s.name).join(', ')}`);
  if (only) return new Set(only);
  const held = scenes.filter(({ name }) => listed || !later(name));
  return new Set(share(new Map(held.map(({ name, views }) => [name, views.length + (MORE[name] ?? 0)])), [], part.of)[part.at - 1].names);
}
