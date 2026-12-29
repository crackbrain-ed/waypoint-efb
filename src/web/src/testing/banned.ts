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

// The words of the pages (design-system/line/content-guide.md). A text comes as a source has it, "{}" where something is filled in.

/** Short forms of flying and of the PC that are written in capitals. Everything else in capitals is only loud. */
const SHORT = new Set(('NM CB OAT STD QNH QFE IAS TAS ATC FL TL TA UTC METAR TAF ATIS SIGMET AIRMET NOTAM CAVOK RVR UNICOM CTAF SELCAL CPDLC ACARS VFR IFR ILS LOC RNAV RNP VOR NDB DME NAV GPS SID STAR '
  + 'TOC TOD ETA ETD ETE CTOT EOBT AGL MSL CG ZFW TOW MTOW MLW APU GPU TCAS LNAV VNAV OFP ICAO IATA MSFS EFB PC PIN ID QR OK MB GB JPG PNG PDF CSV MIT CC BY SA').split(' '));
/** The invented codes and names an example may have: XEXA, XAAAC, XX-AAA, XA101, Example Air. */
const INVENTED = /\b(XAMPLE\d*|XA\d+|X\p{Lu}{3,4}|XX-?\p{Lu}{3})\b|\b(Example|Sample)( \p{Lu}\p{Ll}+)+/gu;
/**
 * Names that keep their capital inside a sentence: days and months, wayPoint's own places, the buttons and fields that a sentence speaks of,
 * and those of another's page as they are written there. One that a single sentence needs goes into its entry of the inventory (names).
 */
const NAMED = new RegExp(String.raw`\b(${[
  '(Mon|Tues|Wednes|Thurs|Fri|Satur|Sun)days?', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat', 'Sun', 'January', 'February', 'March', 'April', 'May', 'June', 'July', 'August', 'September', 'October', 'November', 'December',
  'Jan', 'Feb', 'Mar', 'Apr', 'Jun', 'Jul', 'Aug', 'Sept?', 'Oct', 'Nov', 'Dec',
  'Mach', 'Zulu', 'Captain', 'Windows( Firewall)?', '(?<=Windows Settings, )System', 'Microsoft', 'GitHub', 'OpenStreetMap', 'OurAirports', 'Wi-Fi', 'WebP', 'World Map', 'Community',
  'Fly', 'Flows', 'Logbook', 'Flights', 'Insights', 'Events', 'Settings', 'Plugins', 'Accounts', 'Look', 'Window', 'Notifications', 'Phone and tablet', 'About', 'Recent flights', 'Prepare',
  'Show tips', 'Dark', 'Light', 'As Windows', 'Full', 'Less', 'Charts', 'Radar', 'Online', 'Offline', 'From', 'To', '(?<=\\b(in|into|under) )Details', 'Finish setup', 'Add an app', 'Installed', 'Running now', 'Browse',
  'Dispatch', 'Start', 'Done', 'Change', 'Skip', 'Submit', 'Sign in', 'Sign out', 'Step away', 'File Plan', 'Create Booking', 'Send to',
].join('|')})\b`, 'g');
/** What is pressed or chosen is a control by its name: "Press Start, Complete and Submit yourself". */
const PRESSED = /\b([Pp]ress(es|ed|ing)?|[Cc]hoose) \p{Lu}\p{Ll}+((, | and | or )\p{Lu}\p{Ll}+)*/gu;
/** The kind of a station in its callsign: "XEXA_TWR". Alone it is no word. */
const KIND = /(?<=[\p{Lu}\d…])_(DEL|GND|TWR|APP|DEP|CTR|FSS|OBS)\b/gu;
/** A station by its place: "XEXA Tower". */
const STATION = /(?<=\bX\p{Lu}{3} )(Delivery|Ground|Tower|Departure|Approach|Radar|Control|Cent(er|re)|Information)\b/gu;
/** A picture among the letters. The signs of copyright and trade marks are none. */
export const EMOJI = /(?![©®™])[\p{Extended_Pictographic}\p{Regional_Indicator}\u2600-\u27bf]/u;
/** What greets, praises, begs or fills. None of it is a fact, an ask or a state. A great circle is a line on the globe. */
export const FILLER = new RegExp(String.raw`\b(${[
  'welcome', 'greetings', 'hey', 'hi', 'awesome', 'amazing', 'great(?! circle)', 'wonderful', 'fantastic', 'excellent', 'perfect(ly)?', 'beautiful(ly)?', 'brilliant',
  'stunning', 'superb', 'nice(ly)?', 'lovely', 'powerful', 'seamless(ly)?', 'effortless(ly)?', 'smart(er)?', 'elegant', 'delightful', 'magic(al)?', 'stellar', 'eas(y|ily)',
  'simply', 'successful(ly)?', 'congrat(s|ulations)', 'well done', 'good job', 'please', 'sorry', 'oops', 'whoops', 'enjoy', 'discover', 'elevate', 'supercharge',
  'your journey', 'all set', 'get started', "let['’]s", 'we', "we['’](re|ll|ve)", 'our', 'us',
].join('|')})\b`, 'i');
/** The phrases that another one stands for, whole: "not read", "not known", "no reading", "about", "likely". That a press could not be made is no step. */
export const NEVER = [/can['’]t see ATC/i, /no ATC seen online/i, /nobody is online/i, /(can['’]?t|cannot|could( not|n['’]t)) be read/i, /\bunavailable\b/i, /\bno data\b/i, /\bapprox\b/i, /\best\.\s/i, /nothing to press/i,
  /nothing for you now/i, /\bcountdown\b/i, /(?<!\bcould not make the )\bpress in\b/i, /\bunclear\b/i, /\b(probably|maybe)\b/i];
/** Openers and whole texts that say nothing of what happens, or to what. */
const EMPTY = /^(hello|processing|working on it|something went wrong|an error occurred|get ready|ready to (go|fly|explore|roll)\b|ready to [^.]*\?$|sit back|here['’]s|(loading|error|success|unknown error)[.…]*$|failed[.…]+$)/i;
/** The only greeting there is, with a name and without. */
const GREETING = /^Hi( ?\{\w*\})?, where do you want to go today\?$/;

/** Who knows is said: "wayPoint doesn't know the top of climb.", "two landings wayPoint knows enough about". */
export const UNTOLD = "can or can't be told";

/** What is wrong with a text by its words alone. `names`: what this one sentence may write in capitals. */
export function wordFaults(text: string, names: readonly string[] = []): string[] {
  // What is filled in may be a sentence of its own, so what follows it may begin with a capital.
  const words = text.replace(/\{\w*\}/g, '…'), out: string[] = [];
  const check = (wrong: unknown, fault: string) => { if (wrong) out.push(fault); };
  const own = names.reduce((all, name) => all.replaceAll(name, 'x'), words).replace(KIND, '');
  const plain = own.replace(STATION, 'x').replace(INVENTED, 'x').replace(PRESSED, 'x').replace(NAMED, 'x');
  check(banned.test(words), "the drawing's example data");
  check((own.replace(INVENTED, 'x').match(/\p{Lu}{2,}/gu) ?? []).some((w) => !SHORT.has(w)), 'capitals as style');
  // The first word of a sentence, and of what follows a colon, may have one.
  check(/(?<=[^\s.?!:…·][,;)"”]*\s+["“(]*)\p{Lu}\p{Ll}/u.test(plain), 'a capital inside a sentence');
  check(EMOJI.test(words), 'an emoji');
  check(/!/.test(words), 'an exclamation mark');
  check(/[\u2012-\u2015\u2212]/.test(words), 'a long dash');
  check(/&#?\w+;/.test(words), 'a sign written as code');
  check(!GREETING.test(text) && (FILLER.test(words) || EMPTY.test(words)), 'filler');
  // At the end nothing says why.
  check(/\b(can['’]?t|can ?not) tell[.…]*$/i.test(words.trim()), "a bare can't tell");
  check(/\b(can|could)( ?not|n?['’]?t)? be told\b/i.test(words), UNTOLD);
  return out;
}
