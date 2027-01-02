// What a drawn view may not have (1.0.15, V1b.3), whatever page it is: one press twice, one sentence twice, a sentence that names a press
// which is not there, or a press that is a sentence. The tests of the pages give their scenes to it.

/** A press, and what is sent with it. */
export interface Sent { press: string; args?: unknown; text?: string }

const spaces = (text: string) => text.replace(/\s+/g, ' ').trim();
const nameOf = (e: Element) => spaces(e.getAttribute('aria-label') ?? e.textContent ?? '');
/** What a sentence tells to press, as a rule can read it: "press Check again". A press of another program, or of another page, is no press of this view. */
const TOLD = /\b[Pp]ress (\p{Lu}[\p{L}']+)/gu, ELSEWHERE = /^(Dispatch|Submit|Connect|Generate|Disconnect)$/;
/**
 * Presses that stand once for each thing they belong to, under the same name: how each part was measured, a kind of note that is turned on again,
 * an airport in the row of each of its events, the chosen flight of each goal, and the plugin of each list. "More" is drawn in the head and in the bar, and the width shows one.
 */
const OF_EACH = ['log.measured', 'ins.unmute', 'evt.pick', 'ins.focus.open', 'plg.toPlugins', 'more.open'];

/** The faults of one view, each in words. `known`: a sentence that stands there more often, for a reason its test names. */
export function viewFaults(root: Element, known: readonly string[] = []): string[] {
  const found: string[] = [], drawn = [...root.querySelectorAll('[data-press]')].filter((e) => /^(BUTTON|A)$/.test(e.tagName) && !e.closest('[hidden]')), seen = new Map<string, number>(), said = new Map<string, number>();
  for (const e of drawn) {
    // Where a press picks one of several, its value says which.
    const id = e.getAttribute('data-press')!, key = [id, nameOf(e), ...['value', 'aria-labelledby', 'href'].map((a) => e.getAttribute(a) ?? '')].join(' | ');
    if (!OF_EACH.includes(id)) seen.set(key, (seen.get(key) ?? 0) + 1);
    if (/^wl-button/.test(e.className) && /[.!]$/.test(spaces(e.textContent ?? ''))) found.push(`the press "${spaces(e.textContent!)}" is a sentence`);
  }
  for (const [key, times] of seen) if (times > 1) found.push(`${times} times the press ${key}`);
  const names = drawn.flatMap((e) => [nameOf(e), spaces(e.textContent ?? '')]);
  // What a screen reader hears of a sentence is that sentence once more.
  const wordsOf = (block: Element) => { const own = block.cloneNode(true) as Element; own.querySelectorAll('.wl-said').forEach((e) => e.remove()); return spaces(own.textContent ?? ''); };
  for (const block of [...root.querySelectorAll('p, .wl-sentence, .wl-row__note')].filter((e) => !e.closest('[hidden], [aria-hidden="true"]') && !e.querySelector('p, .wl-sentence'))) {
    for (const one of wordsOf(block).split(/(?<=[.?!]) (?=\p{Lu})/u)) {
      // A word or two, as "Not set up.", is how one thing stands.
      if (one.split(' ').length > 3 && /[.?!]$/.test(one) && !known.includes(one)) said.set(one, (said.get(one) ?? 0) + 1);
      for (const [, word] of one.matchAll(TOLD)) if (!ELSEWHERE.test(word) && !names.some((name) => name.startsWith(word))) found.push(`"${one}" names ${word}, and no press here is called so`);
    }
  }
  for (const [one, times] of said) if (times > 1) found.push(`${times} times "${one}"`);
  return found;
}

/** The presses of a page's data that do the very same: the same id with the same arguments, whatever they are called. */
export function sameTwice(presses: readonly Sent[]): string[] {
  const by = new Map<string, Sent[]>();
  for (const p of presses) { const key = `${p.press} ${JSON.stringify(p.args ?? {})}`; by.set(key, [...(by.get(key) ?? []), p]); }
  return [...by].filter(([, all]) => all.length > 1).map(([key, all]) => `${key}: ${all.map((p) => `"${p.text ?? ''}"`).join(' and ')}`);
}

/** Every press in a page's data: whatever has the id of one and what it is called. */
export function pressesIn(data: unknown): Sent[] {
  if (Array.isArray(data)) return data.flatMap(pressesIn);
  if (!data || typeof data !== 'object') return [];
  const one = data as Record<string, unknown>, own = typeof one.press === 'string' && typeof one.text === 'string' ? [{ press: one.press, args: one.args, text: one.text }] : [];
  return [...own, ...Object.values(one).flatMap(pressesIn)];
}
