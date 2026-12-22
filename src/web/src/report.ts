// A report to GitHub: the link the pilot opens and the text to copy. Pure: wayPoint itself sends nothing.
import { REPO } from './version.ts';

export type ReportKind = 'problem' | 'idea';

/** One thing wayPoint adds, as the core says it. */
export interface ReportFact { id: string; name: string; text: string }

/** What the pilot typed: `what` is what happened, or for an idea what they would like. */
export interface ReportTyped { title: string; what: string; did: string }

/** Longer addresses are not proven to arrive whole through Windows and GitHub. Counted after the encoding. */
export const MAX_LINK = 2000;

/** The fields of the form on GitHub, by the ids in .github/ISSUE_TEMPLATE. */
const FIELDS = { problem: ['title', 'what', 'did', 'details'], idea: ['title', 'wanted', 'details'] } as const;
const ADDRESS = `${REPO}/issues/new`;
const PASTE = 'Paste the copied details here.';

export const reportWords: Record<ReportKind, { heading: string; what: string }> = {
  problem: { heading: 'Report a problem', what: 'What happened' },
  idea: { heading: 'Suggest an improvement', what: 'What you would like' },
};

const details = (facts: ReportFact[]) => facts.map((f) => `${f.name}: ${f.text}`).join('\n');

/** One value behind its "=": nothing in it can end it or begin another. Half a character, as a cut paste leaves, has no encoding. */
const coded = (text: string) => encodeURIComponent(text.replace(/\r\n?/g, '\n').replace(/[\uD800-\uDFFF]/gu, ''))
  .replace(/[!'()*]/g, (c) => `%${c.charCodeAt(0).toString(16).toUpperCase()}`);

/** The text cut at a whole character so that it takes at most `room` characters encoded, with "…" at its end. */
function cut(text: string, room: number): string {
  let left = room - coded('…').length;
  let kept = '';
  for (const c of text) {
    left -= coded(c).length;
    if (left < 0) break;
    kept += c;
  }
  return `${kept}…`;
}

/** Whether a link is the form on wayPoint's own page, with its own fields and nothing else. */
export function isReportLink(href: string, kind: ReportKind): boolean {
  const { protocol, host, pathname, hash, searchParams } = new URL(href);
  const known: string[] = ['template', ...FIELDS[kind]];
  return protocol === 'https:' && host === 'github.com' && pathname === '/crackbrain-ed/waypoint-efb/issues/new' && hash === ''
    && searchParams.get('template') === `${kind}.yml` && [...searchParams.keys()].every((name) => known.includes(name));
}

/**
 * The link with everything in it. Where that is too long the details are to be pasted, and then the texts are cut too,
 * the least needed first: `copies` says that the whole text has to be copied beside it.
 */
export function reportLink(kind: ReportKind, typed: ReportTyped, facts: ReportFact[]): { href: string; copies: boolean } {
  const values: Record<string, string> = { title: typed.title.trim(), [kind === 'idea' ? 'wanted' : 'what']: typed.what.trim(), details: details(facts) };
  if (kind === 'problem') values.did = typed.did.trim();
  const start = `${ADDRESS}?template=${kind}.yml`;
  const link = () => FIELDS[kind].filter((name) => values[name]).reduce((so, name) => `${so}&${name}=${coded(values[name])}`, start);
  const whole = link();
  if (whole.length <= MAX_LINK && isReportLink(whole, kind)) return { href: whole, copies: false };
  values.details = PASTE;
  for (const name of ['did', 'what', 'wanted', 'title']) {
    const over = link().length - MAX_LINK;
    if (over > 0 && values[name]) values[name] = cut(values[name], coded(values[name]).length - over);
  }
  const href = link();
  return { href: isReportLink(href, kind) ? href : start, copies: true };
}

/** The same as plain text, for the clipboard. */
export function reportText(kind: ReportKind, typed: ReportTyped, facts: ReportFact[]): string {
  const parts: [string, string][] = [['Title', typed.title], [reportWords[kind].what, typed.what], ...(kind === 'problem' ? [['What you did before', typed.did] as [string, string]] : []), ['Details', details(facts)]];
  return parts.filter(([, text]) => text.trim()).map(([name, text]) => `${name}\n${text.trim()}`).join('\n\n');
}
