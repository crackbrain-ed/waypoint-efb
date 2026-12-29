// Makes the list of words a report to GitHub may pass: the words of wayPoint's own sentences, taken from the string
// literals of the program. ReportWords.cs lets a word through only when it is in this list, so a stale list is safe:
// a new word becomes "…".
//
//   node tools/report/words.mjs
//
// It writes two lists: the products' names go to the plugins' own, src/WayPoint.Plugins/Report, and all else to the core's.
//
// Run it again when sentences have changed, and read what is new: an airport, a city, an airline, an aircraft, a first
// name or a surname goes into DROP.
import { readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { basename, dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';

/** Names that are neither lower-case nor Capitalised, or that are to pass in capitals. */
const PRODUCTS = ['SimBrief', 'VATSIM', 'vAMSYS', 'Pegasus', 'vPilot', 'GSX', 'Any2GSX', 'Navigraph', 'Flightradar24', 'adsblol'];
const KEPT = new Set([...PRODUCTS, 'wayPoint', 'MSFS', 'Windows', 'GitHub', 'ATC', 'ATIS', 'PIN', 'ID'].flatMap((name) => [name, `${name}'s`]));

/** Read out of the list by hand. Each goes in any case. */
const DROP = [
  // First names and surnames.
  'amber', 'august', 'cut', 'fear', 'frame', 'mark', 'most', 'reg', 'said', 'sun', 'tod', 'violet',
  // Parts of airlines' names.
  'blue', 'green', 'universal',
  // Companies a pilot's account may be with.
  'apple', 'facebook', 'google', 'steam',
  // Programs the pilot may have added: a report counts them and does not name them.
  'discord', 'little', 'navmap', 'volanta',
  // The names of the plugins' tints: colours, some of them first names, surnames or an airline.
  'azure', 'copper', 'cyan', 'indigo', 'olive', 'plum', 'rose', 'sand', 'slate', 'teal',
  // In the plugins' manifests these are parts of folders and names of settings and variables, and no sentence has them.
  'bin', 'boarded', 'cargo', 'dat', 'identity', 'keys', 'pro',
  // The names of the conditions in a set of flights: two of them are first names, and no sentence has them.
  'eve', 'ga', 'len', 'rwy', 'un', 'wd',
  // The beginning of an address: only the plugins' own addresses have it.
  'www',
];

/** Stands where a value goes into a sentence: a word it touches is no word. */
const HOLE = '\uFFFC';

/**
 * Every string literal of a C# source, those inside the holes of an interpolated one too. The raw ones are left out:
 * they hold scripts and SQL, no sentences.
 */
export const literals = (source) => literalsAt(source).map((l) => l.text);

/** The same with the place each one begins at. */
export function literalsAt(source) {
  const found = [];
  /** Reads code from i up to the closing brace of a hole, or to the end. Returns where it stopped. */
  function code(i, inHole) {
    for (let depth = 0; i < source.length;) {
      const two = source.slice(i, i + 2);
      const opens = /^(\$*)(@?)(\$?)("{3,}|")/.exec(source.slice(i, i + 20));
      if (two === '//') i = after('\n', i);
      else if (two === '/*') i = after('*/', i + 2);
      else if (opens) i = text(i + opens[0].length, opens[4], opens[1].length + opens[3].length, opens[2] === '@');
      else if (source[i] === "'") i = after("'", source[i + 1] === '\\' ? i + 3 : i + 1);
      else if (inHole && depth === 0 && source[i] === '}') return i;
      else {
        if (source[i] === '{') depth++;
        if (source[i] === '}') depth--;
        i++;
      }
    }
    return i;
  }
  function after(mark, i) {
    const at = source.indexOf(mark, i);
    return at < 0 ? source.length : at + mark.length;
  }
  /** Reads a literal from behind its opening quotes. Returns where the code goes on. */
  function text(i, quotes, dollars, verbatim) {
    const from = i;
    const raw = quotes.length > 2;
    const braces = raw ? dollars : 1;
    let said = '';
    while (i < source.length) {
      if (verbatim && source.startsWith('""', i)) { said += '"'; i += 2; }
      else if (source.startsWith(quotes, i)) { i += quotes.length; break; }
      else if (!raw && !verbatim && source[i] === '\\') {
        const coded = /^\\u([0-9a-fA-F]{4})/.exec(source.slice(i, i + 6));
        said += coded ? String.fromCharCode(parseInt(coded[1], 16)) : 'nrt'.includes(source[i + 1]) ? ' ' : source[i + 1];
        i += coded ? 6 : 2;
      }
      else if (dollars && !raw && (source.startsWith('{{', i) || source.startsWith('}}', i))) { said += source[i]; i += 2; }
      else if (dollars && source.startsWith('{'.repeat(braces), i)) { said += HOLE; i = code(i + braces, true) + braces; }
      else said += source[i++];
    }
    if (!raw) found.push({ text: said, from });
    return i;
  }
  code(0, false);
  return found;
}

/** The words of one literal, cut as ReportWords.cs cuts: at white space, without the punctuation at the ends. */
export function words(literal) {
  return literal.split(/\s+/).map((token) => token.replace(/^[.,:;!?()[\]'"|]+|[.,:;!?()[\]'"|]+$/g, ''))
    .filter((word) => KEPT.has(word) || /^a$/i.test(word) || /^(?=.{2,20}$)[A-Za-z][a-z']*$/.test(word));
}

/** The whole list: sorted, without the dropped ones, and without a Capitalised word whose lower-case form is there. */
export function list(sources, drop = DROP) {
  const gone = new Set(drop.map((word) => word.toLowerCase()));
  const all = new Set(sources.flatMap(literals).flatMap(words).filter((word) => !gone.has(word.toLowerCase())));
  return [...all].filter((word) => word === word.toLowerCase() || KEPT.has(word) || !all.has(word.toLowerCase())).sort();
}

/** The list in two: the products' names, in any case and with their "'s", and the rest. */
export function parted(all) {
  const products = new Set(PRODUCTS.flatMap((name) => [name, `${name}'s`]).map((name) => name.toLowerCase()));
  return { core: all.filter((word) => !products.has(word.toLowerCase())), plugins: all.filter((word) => products.has(word.toLowerCase())) };
}

/** Where each of the two is. */
export const FILES = { core: 'src/WayPoint.Core/Report/report-words.txt', plugins: 'src/WayPoint.Plugins/Report/report-words.txt' };

const root = resolve(dirname(fileURLToPath(import.meta.url)), '../..');

/** The program's own sources. The example flights, the invented pages and the list of airports are no sentences of wayPoint's. */
export function sources() {
  return ['src/WayPoint.Core', 'src/WayPoint.App', 'src/WayPoint.Plugins'].flatMap((folder) => readdirSync(join(root, folder), { recursive: true })
    .filter((file) => file.endsWith('.cs') && !/^(bin|obj|Replay)[\\/]/.test(file) && !/^Fake|^KnownAirports\.cs$/.test(basename(file)))
    .map((file) => readFileSync(join(root, folder, file), 'utf8')));
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  const made = list(sources());
  for (const [name, words] of Object.entries(parted(made))) writeFileSync(join(root, FILES[name]), `${words.join('\n')}\n`);
  console.log(`${made.length} words`);
}
