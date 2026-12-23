// "Where do I find it?": one or two plain steps, the official page (it opens in the pilot's own browser) and a line for when it isn't
// there. Each plugin declares its own; only the PIN's is wayPoint's.
import type { CatalogueHelp } from './state.ts';
import { helpOf } from './tools.ts';

export const PIN = 'pin';

const pinHelp: CatalogueHelp = {
  steps: ['You set the PIN here: 4 to 8 digits.', 'It is asked only by phones and tablets on your Wi-Fi, never on this PC.'],
  cant: 'Forgot it? Set a new one here; phones and tablets then sign in again.',
};

/** Null where nobody says anything. */
export const findHelp = (id: string): CatalogueHelp | null => (id === PIN ? pinHelp : helpOf(id));

/** The link of a help; null for one that is not https on a host its plugin declares. */
export function findLink({ link, words, hosts }: CatalogueHelp): { url: string; words: string } | null {
  if (!link || !words) return null;
  try {
    const { protocol, hostname, port, username, password } = new URL(link);
    return protocol === 'https:' && !port && !username && !password && !!hosts?.includes(hostname) ? { url: link, words } : null;
  } catch {
    return null;
  }
}
