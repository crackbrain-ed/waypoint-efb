// Every text a pilot can read, from the sources: the pages, the tablet, the core, the plugins, the app with its notifications.
//
//   node tools/words/inventory.mjs [<folder to write texts.json and texts.md to>]
//
// The kind and the marks are guesses by the words alone; a person reads the list.
import { readdirSync, readFileSync, writeFileSync } from 'node:fs';
import { basename, dirname, join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import { literalsAt } from '../report/words.mjs';
import { neverIn, overLimits } from '../../src/web/src/testing/banned.ts';
import { isWords, saidIn } from '../../src/web/src/testing/copy.ts';

const root = resolve(dirname(fileURLToPath(import.meta.url)), '../..');
const read = (path) => readFileSync(join(root, path), 'utf8');
const under = (folder, ends) => readdirSync(join(root, folder), { recursive: true }).map((f) => `${folder}/${f.replaceAll('\\', '/')}`)
  .filter((f) => ends.test(f) && !/\/(bin|obj|node_modules|Replay|testing|vendor|source)\/|\.test\.|\/Fake\w+\.cs$|KnownAirports\.cs$|\.d\.ts$/.test(f)).sort();

/** What stands before a literal on its statement and says that no pilot reads it. */
const UNREAD = /\blog\??(\.\w+)?\($|\b_?log\??\.(Invoke|Write)\(|\bthrow new \w+|\bnew \w*Exception\(|\bRegex\b|GeneratedRegex|JsonPropertyName|\.(Contains|StartsWith|EndsWith|IndexOf|Replace|Split|Equals|GetProperty|TryGetProperty|GetValue|OpenSubKey|Matches|Execute\w*|MapGet|MapPost)\(\s*\$?@?"?$/i;
/** Addresses, code, queries, files, headers. */
const TECHNICAL = /:\/\/|[^{]\}\s*$|[{;]\s*$|=>|==|\bSELECT\b|\bINSERT\b|\bDELETE FROM\b|^DELETE$|^Sec-|^<|^(App versions|Notifications?|Updates|Reset|Backup|Open on the PC|Start with Windows|Installed aircraft not read|Plugin \{\}|Start):|\bUPDATE \w+ SET\b|\bCREATE (TABLE|INDEX)|\bfunction\b|\.(exe|dll|json|js|css|png|xml|log|db)$|^[\w.-]+\/[\w./-]+|^[\w-]+=|^(SOFTWARE|Software|SYSTEM)\\|text\/|^#|\\\\|^\[|^--/;

function csharp(path) {
  const source = read(path), out = [];
  for (const { text, from } of literalsAt(source)) {
    const begin = Math.max(source.lastIndexOf(';', from), source.lastIndexOf('\n\n', from), from - 400, 0), said = text.replaceAll('\uFFFC', '{}').trim().replace(/\s+/g, ' ');
    if (!isWords(said) || TECHNICAL.test(said) || UNREAD.test(source.slice(begin, from))) continue;
    // One word with a capital is a label or a name of the code: only one that reads as a word on its own stays.
    if (!/\s/.test(said) && (/[a-z][A-Z]|[_\d:/\\]/.test(said) || said.length < 3)) continue;
    out.push({ text: said, line: source.slice(0, from).split('\n').length });
  }
  return out;
}

const script = (path) => saidIn(path.replace(/\.js$/, '.ts'), read(path)).map(({ text, line }) => ({ text, line }));

const SOURCES = [
  ['page', under('src/web/src', /\.(tsx?|json)$/).filter((f) => !/\/ui\/gallery\/|\/wire\/(values|presses)\//.test(f)), script],
  ['tablet', under('tablet', /\.js$/), script],
  ['core', under('src/WayPoint.Core', /\.cs$/), csharp],
  ['plugins', [...under('src/WayPoint.Plugins', /\.cs$/), ...under('src/WayPoint.VPilotPlugin', /\.cs$/)], csharp],
  ['app', under('src/WayPoint.App', /\.cs$/), csharp],
];

/** The kind of a text, the first that fits. */
const KINDS = [
  ['notification', (t, f) => /Notifications\/|Toast|SimCards|CardDeck/.test(f)],
  ['question', (t) => /\?$/.test(t)],
  ['unsure', (t) => /\bmay have\b|\bmight\b|\b(not known|doesn't know) (if|whether)\b|can't (tell|see) (if|whether)/i.test(t)],
  ['no undo', (t) => /can't be undone|for good|\bdeletes?\b|\berases?\b/i.test(t)],
  ['fault', (t) => /\b(could not|couldn't|can't|cannot|didn't|did not|failed|wrong|stopped answering|isn't answering|no connection|not read|was refused)\b/i.test(t)],
  ['not there', (t) => /^(no|none|nothing|not|nobody)\b/i.test(t)],
  ['caution', (t) => /\b(storms?|turbulence|icing|low fuel|unstable|late|check the)\b/i.test(t) && /\s/.test(t)],
  ['waiting', (t) => /\b(waiting|waits|is starting|loading|checking|looking for|reading|asks|keeps?)\b/i.test(t)],
  ['ask', (t) => /^(press|open|sign in|start|set|enter|type|choose|pick|tick|look|check)\b.*\.$|\bpress [A-Z{]/i.test(t)],
  ['action or label', (t) => !/[.:]$/.test(t) && t.split(' ').length <= 4],
  ['sentence', () => true],
];
const STEP = /\b(press|open|sign|start|try|check|look|set|choose|pick|enter|type|restart|connect|ask|again|yourself|keeps?|until|then|when)\b/i;
/** The guessed kinds that have limits in wording.md. */
const LIMITED = { question: 'question', unsure: 'unsure', 'no undo': 'confirm', fault: 'fault', 'not there': 'empty', caution: 'caution', waiting: 'waiting' };
/** By the tables of wording.md: a phrase of "Never" and what goes over a limit. The rest by the words themselves. */
const MARKS = [
  ['never', (t) => neverIn(t).length > 0],
  ['vague', (t) => /\bmay have\b|\bsomething\b|\bsome of\b|\bproblem\b|\bissue\b|\bin time\b|\bsoon\b|\bright now\b|\bthings?\b/i.test(t)],
  ['no next step', (t, kind) => (kind === 'fault' || kind === 'unsure') && /\.$/.test(t) && !STEP.test(t)],
  ['long', (t) => overLimits(t).some((x) => x.startsWith('over'))],
  ['three dots', (t) => overLimits(t).some((x) => x.startsWith('three dots'))],
  ['over its kind', (t, kind) => kind in LIMITED && overLimits(t, LIMITED[kind]).some((x) => x.startsWith(LIMITED[kind]))],
];

export function inventory() {
  const all = new Map();
  for (const [part, files, reader] of SOURCES) for (const file of files) for (const { text, line } of reader(file)) {
    const kind = KINDS.find(([, is]) => is(text, file))[0], had = all.get(text) ?? { text, kind, marks: MARKS.filter(([, is]) => is(text, kind)).map(([name]) => name), places: [] };
    had.places.push(`${part}:${file.replace(/^src\/(web\/src\/)?/, '')}:${line}`);
    all.set(text, had);
  }
  return [...all.values()];
}

/** What is the same but for case, stops and what is filled in. */
export function nearlyTheSame(list) {
  const by = Map.groupBy(list, ({ text }) => text.toLowerCase().replace(/\{\}/g, '').replace(/[^\p{L}\d]+/gu, ' ').trim());
  return [...by.values()].filter((same) => same.length > 1 && /\s/.test(same[0].text)).map((same) => same.map((s) => s.text));
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const list = inventory(), count = (of) => Object.entries(Object.groupBy(list.flatMap(of), (x) => x)).map(([k, v]) => [k, v.length]).sort((a, b) => b[1] - a[1]);
  console.log(`${list.length} texts`); console.log('part', count((x) => [...new Set(x.places.map((p) => p.split(':')[0]))])); console.log('kind', count((x) => [x.kind])); console.log('mark', count((x) => x.marks));
  const to = process.argv[2];
  if (to) {
    writeFileSync(join(to, 'texts.json'), `[\n${list.map((x) => JSON.stringify(x)).join(',\n')}\n]\n`);
    const lines = KINDS.flatMap(([kind]) => { const of = list.filter((x) => x.kind === kind); return [`\n## ${kind} (${of.length})\n`, ...of.map((x) => `- ${x.text}${x.marks.length ? ` **[${x.marks.join(', ')}]**` : ''} · ${x.places.slice(0, 3).map((p) => `${basename(p.split(':')[1])}:${p.split(':')[2]}`).join(', ')}${x.places.length > 3 ? ` +${x.places.length - 3}` : ''}`)]; });
    writeFileSync(join(to, 'texts.md'), `# Every text (${list.length})\n${lines.join('\n')}\n\n## Nearly the same\n\n${nearlyTheSame(list).map((s) => `- ${s.join(' | ')}`).join('\n')}\n`);
  }
}
