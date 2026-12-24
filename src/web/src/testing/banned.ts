// The frames' example data. It lives in the frames and nowhere else: the sources, the fixtures and the rendered
// page are all checked against this one list.
export const banned = new RegExp([
  String.raw`\bDNV ?\d*\b`, 'LBSF', 'EDDF', 'EDDK', 'LOWW', 'LGAV', 'XA-?DNA',
  'Danube', 'Vasil Levski', 'Sofia', 'Frankfurt', 'Cologne', 'Athens', 'Vienna',
  String.raw`\bA320\b`, 'Fenix', 'INIT REQUEST',
  'NISVA', 'ARSIN', 'KEROP', 'VAGEN', 'EMPAX', 'SPESA', 'REDGO',
  String.raw`[Rr]unway (27|09|25[LCR])\b`, String.raw`\bFL3[68]0 `,
  String.raw`(19:4[02]|19:5[25]|20:1[46]|21:3[56]|22:0[1-5]|22:1[13]|19:1[23])Z`,
  '8,400', '66,240', '1,742', '96 of 162', String.raw`\b1021\b`, '1234567',
].join('|'));

// The words of the new pages (design-system/line/content-guide.md). A text comes as a source has it, "{}" where something is filled in.

/** Short forms of flying and of the PC that are written in capitals. Everything else in capitals is only loud. */
const SHORT = new Set(['STD', 'QNH', 'QFE', 'IAS', 'ATC', 'FL', 'UTC', 'METAR', 'ATIS', 'PC', 'PIN', 'ID', 'QR', 'VFR', 'IFR', 'ILS', 'RNAV', 'VOR', 'ICAO', 'IATA']);
/** The invented codes an example may have. */
const INVENTED = /^(XAMPLE|X\p{Lu}{3})$/u;
/** Names that keep their capital inside a sentence: wayPoint's own places among them, and buttons of another's page as they are written there. */
const NAMED = /\b(Mach|Zulu|Windows|Fly|Flows|Logbook|Insights|Events|Settings|File Plan|press Generate)\b/g;
/** What greets, praises, begs or fills. None of it is a fact, an ask or a state. */
const FILLER = new RegExp(String.raw`\b(${[
  'welcome', 'hello', 'greetings', 'hey', 'hi', 'awesome', 'amazing', 'great', 'wonderful', 'fantastic', 'excellent', 'perfect(ly)?', 'beautiful(ly)?', 'brilliant',
  'stunning', 'superb', 'nice(ly)?', 'lovely', 'powerful', 'seamless(ly)?', 'effortless(ly)?', 'smart(er)?', 'elegant', 'delightful', 'magic(al)?', 'stellar', 'eas(y|ily)',
  'simply', 'successful(ly)?', 'congrat(s|ulations)', 'well done', 'good job', 'please', 'sorry', 'oops', 'whoops', 'enjoy', 'discover', 'elevate', 'supercharge',
  'your journey', 'all set', 'get started', "let['’]s", 'we', "we['’](re|ll|ve)", 'our', 'us',
].join('|')})\b`, 'i');
/** Openers and whole texts that say nothing of what happens, or to what. */
const EMPTY = /^(processing|working on it|something went wrong|an error occurred|get ready|ready to|sit back|here['’]s|(loading|error|success|failed|unknown error)[.…]*$)/i;
/** The only greeting there is, with a name and without. */
const GREETING = /^Hi( \{\w*\})?, where do you want to go today\?$/;

/** What is wrong with a text by its words alone. */
export function wordFaults(text: string): string[] {
  const words = text.replace(/\{\w*\}/g, '0'), out: string[] = [];
  const check = (wrong: unknown, fault: string) => { if (wrong) out.push(fault); };
  check(banned.test(words), "the drawing's example data");
  check((words.match(/\p{Lu}{2,}/gu) ?? []).some((w) => !SHORT.has(w) && !INVENTED.test(w)), 'capitals as style');
  // The first word of a sentence, and of what follows a colon, may have one.
  check(/(?<=[^\s.?!:…·][,;)"”]*\s+["“(]*)\p{Lu}\p{Ll}/u.test(words.replace(NAMED, 'x')), 'a capital inside a sentence');
  check(/[\p{Extended_Pictographic}\p{Regional_Indicator}\u2600-\u27bf]/u.test(words), 'an emoji');
  check(/!/.test(words), 'an exclamation mark');
  check(/[\u2012-\u2015\u2212]/.test(words), 'a long dash');
  check(/&#?\w+;/.test(words), 'a sign written as code');
  check(!GREETING.test(text) && (FILLER.test(words) || EMPTY.test(words)), 'filler');
  check(/\b(can['’]?t|can ?not) (tell|be told)[.…]?$/i.test(words.trim()), "a bare can't tell");
  return out;
}
