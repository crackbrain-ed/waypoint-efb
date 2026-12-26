// Which pages the runs of the tablet and the phone walk: those of today, or the new ones (?look=line). Both have the same rules, and what a rule
// reads by its class names stands beside each other in the run.
//
//   npm run test:tablet-finger -- --look line
//
// The new pages become the default with one word here. The pages of today and what is read of them go with G1b.
const DEFAULT = 'today';

/** 'today' or 'line'. */
export function lookOf(args) {
  const at = args.indexOf('--look'), look = at < 0 ? DEFAULT : args[at + 1];
  if (look !== 'today' && look !== 'line') throw new Error(`--look is today or line, not ${look}`);
  return look;
}
