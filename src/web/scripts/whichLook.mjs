// Which pages a run walks: the new ones, or those of before, which are drawn only at ?look=old. Both have the same rules, and what a rule
// reads by its class names stands beside each other in the run.
//
//   npm run test:tablet-finger -- --look today
//
// The old pages and what is read of them go with G1b.
const DEFAULT = 'line';
/** What the address holds for each. The new pages need no word. */
const WORD = { line: '', today: 'look=old' };

/** 'today' or 'line'. */
export function lookOf(args) {
  const at = args.indexOf('--look'), look = at < 0 ? DEFAULT : args[at + 1];
  if (!Object.hasOwn(WORD, look)) throw new Error(`--look is today or line, not ${look}`);
  return look;
}
/** The address of the program with these pages. `more` is what else it holds, as '&motion=still'. */
export function addressOf(url, look, more = '') {
  const said = [WORD[look], more.replace(/^&/, '')].filter(Boolean).join('&');
  return said ? `${url}?${said}` : url;
}
