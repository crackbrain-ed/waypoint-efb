// What the tests of the maps read: the pinned answers of the core, its C# sources, and arguments for each press.
import { readdirSync, readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { cataloguePage, catalogue } from './plugins.ts';
import type { PressRow } from '../wire/rows.ts';
import type { ReaderId } from '../wire/select.ts';
import type { PressId } from '../wire/presses/index.ts';

// Before anything of the page's own is loaded that asks which version it is.
(globalThis as { __TABLET__?: boolean }).__TABLET__ ??= false;
const { presses } = await import('../wire/presses/index.ts');
const { createSession } = await import('../session.ts');

const root = new URL('../../../../', import.meta.url);
export const file = (path: string): string => readFileSync(new URL(path, root), 'utf8').replaceAll('\r\n', '\n');
/** Every file under a folder of the repository, by its path from there. */
export const under = (folder: string, ending: RegExp): string[] =>
  readdirSync(fileURLToPath(new URL(folder, root)), { recursive: true, encoding: 'utf8' }).map((f) => `${folder}${f.replaceAll('\\', '/')}`)
    .filter((f) => ending.test(f) && !/\/(bin|obj|node_modules)\//.test(f)).sort();

const json = (folder: string) => under(`tests/fixtures/${folder}/`, /\.json$/).map((path): [string, unknown] => [path, JSON.parse(file(path))]);
export type Answer = ReaderId extends `${infer A}.${string}` ? A : never;
/** The core's pinned answers, by what they answer. None of the last eleven is pinned. */
export const answers = (): Record<Answer, [string, unknown][]> => ({
  live: json('snapshots'), lists: json('airline'), setup: json('setup'), insights: json('insights'), debrief: json('debriefs'), flight: json('insights-pages').filter(([path]) => path.includes('/flight-')), flightSet: json('insights-pages').filter(([path]) => path.includes('/set-')), moments: json('insights-pages').filter(([path]) => path.includes('/moments-')),
  plugins: [['tests/fixtures/pin/catalogue-on.json', { ...catalogue(), page: cataloguePage() }]],
  events: [], approaches: [], history: [], profiles: [], airports: [], lock: [], pin: [], phone: [], reset: [], backup: [], tablet: [], notify: [],
});

/** One value or more: an empty list has none, a list of values that are all missing neither. */
export const holds = (value: unknown): boolean =>
  value !== null && value !== undefined && (!Array.isArray(value) || value.some((v) => v !== null && v !== undefined));

const flight = 'example-flight', version = 'v1', ask = { type: 'XTWN', range: '50', split: 'to' }, on = { version, on: true };
/** A field of a plugin as the catalogue names it, one of each way: plain, with a value of its own, and the general route. */
const saves = { route: '/api/setup/simbrief', field: 'value', with: { from: 'connections' } }, key = { route: '/api/setup/fr24', field: 'token' };
const question = { cause: 'simClosed', at: '2026-01-02T10:00:00Z' };
/** What each press is called with: more than once where it sends more than one thing. Invented. */
export const samples: Record<string, unknown[]> = {
  'fl.again': [{ id: 'f1' }], 'fs.again': [{ set: 'type=XTWN' }], 'ins.last.move.again': [{ id: 'f1' }], 'fl.move.again': [{ id: 'f1' }], 'ins.last.inside.again': [{ id: 'f1' }],
  'evt.site': [{ page: ['airline-event', '1'] }],
  'fly.dispatch': [{ scenario: 'justFly', from: 'XEXA', to: 'XEXB' }, { scenario: 'other', from: 'XEXA', to: 'XEXB' }],
  'fly.signIn': [{ site: 'example' }],
  'fly.lists.read': [{ again: true }],
  'fly.lists.aircraft': [{ to: 'XEXB', callsign: 'XAMPLE1', departs: '10:00', version }],
  'fly.airline.switch': [{ id: '1', name: 'Example Air' }],
  'fly.jumpseat': [{ icao: 'XEXB', notThrough: false }, { icao: 'XEXB', notThrough: true }],
  'fly.profiles.read': [{ type: 'XTWN', registration: 'X-AAAA' }],
  'fly.events.read.airline': [{ again: true }],
  'fly.airports.find': [{ typed: 'XE' }],
  'dis.usePlan': [{ flight, requestId: 'r1' }],
  'dis.flyBooking': [{ flight, from: 'XEXA', to: 'XEXD' }, { flight, from: null, to: null }],
  'dis.useAirports': [{ flight, requestId: 'r1', from: 'XEXA', to: 'XEXB' }],
  'dis.back': [{ flight }],
  'dis.open': [{ flight }, { flight, book: true }],
  'dis.filingOpen': [{ flight }, { flight, site: true }],
  'dis.skip': [{ flight, ask: 'connect' }], 'dis.done': [{ flight, ask: 'connect' }],
  'dis.stop': [{ flight, round: 1 }], 'deb.leave': [{ flight, round: 1 }], 'close.keep': [{ round: 1 }], 'close.now': [{ round: 1 }],
  'net.track': [{ flight, at: '2026-01-02T10:00:00Z' }],
  'net.reconnect': [{ flight, press: 'back' }, { flight, press: 'connect' }],
  'deb.done': [{ flight }, { flight, without: true }], 'deb.flyOn': [{ flight, disconnect: true }],
  ...Object.fromEntries(['yes', 'no', 'other', 'say', 'undo'].map((press) => [`going.${press}`, [{ flight, airport: 'XEXA', at: '2026-01-02T10:00:00Z', now: '2026-01-02T10:00:10Z' }]])),
  'deb.mute': [{ topic: 'descentLate', forGood: true }], 'ins.unmute': [{ topic: 'descentLate' }],
  'hung.wait': [{ flight, since: '2026-01-02T10:00:00Z' }], 'hung.crashed': [{ flight, since: '2026-01-02T10:00:00Z' }],
  ...Object.fromEntries(['sendIt', 'noReport', 'later', 'stay', 'disconnect'].map((press) => [`end.${press}`, [{ flight }]])),
  'int.resume': [{ flight, question }], 'int.end': [{ flight, question }],
  'app.answer': [{ key: 'k1', start: true }],
  'lock.unlock': [{ pin: '2468' }],
  'report.open': [{ kind: 'problem', last: false }], 'report.site': [{ kind: 'problem' }],
  'update.press': [{ press: 'check' }, { press: 'later' }, { press: 'install' }],
  'flows.switch': ['plan', 'book', 'file', 'connect', 'tracker', 'report', 'start'].map((does) => ({ ...on, does })),
  'flows.disconnectAfter': [{ version, value: 'after10' }], 'flows.move': [{ version, scenario: 'justFly', id: 'example', up: true }], 'flows.swap': [{ version, to: 'example' }],
  'flows.app.on': [{ ...on, id: 'example' }], 'flows.app.moment': [{ version, id: 'example', moment: 'onStart' }], 'flows.app.close': [{ version, id: 'example', close: true }],
  'flows.app.options': [{ version, id: 'example', options: '-x' }], 'flows.app.project': [{ version, id: 'example', project: 'example/app' }], 'flows.app.forget': [{ version, id: 'example' }], 'flows.app.skip': [{ id: 'example' }], 'flows.add.list': [{ from: 'installed' }],
  'flows.startTool.start': [{ version, id: 'example', start: true }], 'flows.startTool.close': [{ version, id: 'example', close: true }],
  'set.read': [{ turn: 1 }], 'plg.read': [{ turn: 1 }], 'acct.find': [{ page: ['help-example'] }],
  'acct.save': [{ version, value: 'example', save: saves }, { version, value: 'example', save: { route: '/api/setup/airline', field: 'value' } }, { version, value: '1', save: { route: '/api/setup/vatsim', field: 'value' } }],
  'acct.browser': [{ version, value: true, save: { route: '/api/setup/simbrief/browser', field: 'on' } }],
  'acct.key.save': [{ version, value: 'example', save: key }], 'acct.key.remove': [{ version, remove: { route: '/api/setup/fr24/remove' } }], 'acct.key.limit': [{ version, value: 2000, save: { route: '/api/setup/fr24-ceiling', field: 'ceiling' } }],
  'acct.sign': [{ save: { route: '/api/sessions/vatsim/sign-in' } }],
  'plg.use.app': [{ version, ticked: ['example'] }],
  'plg.use.plugin': [{ on: true, use: { route: '/api/plugins/example/settings', field: 'value', with: { key: 'use', version } } }],
  'set.name': [{ version, name: 'Captain' }, { version, name: '' }],
  'set.notify': [{ ...on, which: 'away' }], 'set.notify.where': [{ version, where: 'sim' }],
  'set.bg.pick': [{ version, picture: 'none' }], 'set.bg.show': [{ version, strength: 40 }], 'set.bg.tint': [{ version, tint: 'blue' }], 'set.bg.boxes': [{ version, solid: 90 }],
  'set.wallpaper.add': [{ version, picture: new Blob(['a']), thumb: new Blob(['b']) }], 'set.wallpaper.remove': [{ version, id: 'example' }],
  'set.look.motion': [{ version, less: true }],
  'set.pin.set': [{ pin: '2468' }], 'set.pin.remove': [{ current: '2468' }], 'set.pin.lockAfter': [{ minutes: 15 }], 'set.phone.on': [{ on: true, address: '192.168.0.20' }],
  'set.phone.read': [{ turn: 1 }], 'set.pin.read': [{ turn: 1 }], 'set.backup.read': [{ turn: 1 }], 'set.tablet.read': [{ turn: 1 }], 'set.notify.read': [{ turn: 1 }], 'set.reset.read': [{ turn: 1 }], 'set.page': [{ page: ['about-page'] }],
  'set.reset': [{ kind: 'settings', word: '', copy: false }, { kind: 'settings', word: '', copy: true }],
  'set.backup.on': [{ on: true }], 'set.backup.use': [{ at: '2026-01-02T10:00:00Z' }],
  'hist.question.change': [{ version, value: '1', history: 'keep', save: { route: '/api/setup/vatsim', field: 'value' } }], 'hist.question.skip': [{ version, history: 'remove' }], 'hist.bring': [{ preview: 's1' }],
  'first.save.name': [{ version, value: 'example' }, { version, value: '' }],
  'first.save.scenarios': [{ version, scenarios: ['justFly'] }], 'first.save.tools': [{ version, ticked: ['example'] }], 'first.done': [{ version, later: false }],
  'ins.goals.save': [{ goals: [{ id: 'stable', from: null, to: null }], version }],
  'ins.answers.open': [{ q: 'landing' }, { q: 'landing', type: 'XTWN' }], 'ins.answers.type': [{ type: 'XTWN' }], 'ins.answer.again': [{ q: 'landing' }, { q: 'landing', ask }],
  'ins.answer.type': [{ q: 'landing', ask }], 'ins.answer.range': [{ q: 'landing', ask }], 'ins.answer.split': [{ q: 'landing', ask }],
};
/** For the rows not named above: a value where one is typed, the version where the setup takes it, else the flight. */
const typed = /^first\.save\./, ofSetup = /^(flows|acct|set|first|more\.figures)/;
export const argsOf = (id: PressId | string): unknown[] => samples[id]
  ?? (typed.test(id) && id !== 'first.save.book' ? [{ version, value: 'example' }] : ofSetup.test(id) ? [on] : [{ flight }]);

/** The fields of an interface, or of an object type within it: "Snapshot", "Insights.home". Null when there is none. */
export function fieldsOf(source: string, path: string): Map<string, string> | null {
  const [name, ...inner] = path.split('.');
  const at = new RegExp(`interface ${name}\\b[^{]*\\{`).exec(source);
  if (!at) return null;
  let fields = members(source.slice(at.index + at[0].length));
  const base = /extends (\w+)/.exec(at[0])?.[1];
  if (base) fields = new Map([...fieldsOf(source, base) ?? [], ...fields]);
  for (const step of inner) {
    const type = fields.get(step);
    if (type === undefined) return null;
    const open = type.indexOf('{');
    const next = open >= 0 ? members(type.slice(open + 1)) : fieldsOf(source, /\w+/.exec(type)?.[0] ?? '');
    if (!next) return null;
    fields = next;
  }
  return fields;
}
/** The names and types up to the brace that closes. Comments are left out. */
function members(text: string): Map<string, string> {
  const found = new Map<string, string>();
  const plain = text.replace(/\/\*[\s\S]*?\*\/|\/\/.*/g, '');
  let depth = 0, from = 0;
  const take = (to: number) => {
    const field = /^\s*(?:readonly )?(\w+)\??:\s*([\s\S]*)$/.exec(plain.slice(from, to));
    if (field) found.set(field[1], field[2].trim());
    from = to + 1;
  };
  for (let i = 0; i < plain.length; i++) {
    if ('{([<'.includes(plain[i])) depth++;
    else if ('})]>'.includes(plain[i])) { if (--depth < 0) { take(i); break; } } else if (depth === 0 && (plain[i] === ';' || plain[i] === '\n')) {
      // A union goes on over the end of a line.
      if (plain[i] === '\n' && /^\s*\|/.test(plain.slice(i + 1))) continue;
      take(i);
    }
  }
  return found;
}

/** Cut at the given sign where no bracket and no text in quotes is open. */
export function parts(text: string, by: string): string[] {
  const found: string[] = [];
  let depth = 0, from = 0, quoted = false;
  for (let i = 0; i <= text.length; i++) {
    if (text[i] === "'") quoted = !quoted;
    else if (!quoted && '{([<'.includes(text[i] ?? ' ')) depth++;
    else if (!quoted && '})]>'.includes(text[i] ?? ' ')) depth--;
    if (i === text.length || (text[i] === by && depth === 0 && !quoted)) { found.push(text.slice(from, i).trim()); from = i + 1; }
  }
  return found.filter(Boolean);
}

/** Where a value is not what its type says: a field too many or missing, a null or a text the type does not know. Types it can't read are named too. */
export function misfits(source: string, type: string, value: unknown, at = type): string[] {
  const told = parts(type, '|');
  if (told.length > 1) return told.some((t) => misfits(source, t, value, at).length === 0) ? []
    : value === null ? [`${at}: null`] : told.filter((t) => t !== 'null').map((t) => misfits(source, t, value, at)).sort((a, b) => a.length - b.length)[0];
  const list = /^(?:\((.*)\)|([\s\S]*))\[\]$/.exec(type);
  if (list) return Array.isArray(value) ? value.flatMap((v, i) => misfits(source, list[1] ?? list[2], v, `${at}[${i}]`)) : [`${at}: no list`];
  if (type === 'null') return value === null ? [] : [`${at}: not null`];
  if (['string', 'number', 'boolean'].includes(type)) return typeof value === type ? [] : [`${at}: ${value === null ? 'null' : typeof value} for ${type}`];
  if (type.startsWith("'")) return `'${String(value)}'` === type ? [] : [`${at}: ${String(value)}`];
  // The ways from counts to their flights: only counts the type names, each with a text.
  const ways = /^Sets<(.*)>$/.exec(type);
  if (ways) return value === null || typeof value !== 'object' ? [`${at}: no ways`]
    : Object.entries(value).filter(([k, v]) => typeof v !== 'string' || !parts(ways[1], '|').includes(`'${k}'`)).map(([k]) => `${at}.${k} is not typed`);
  if (type.startsWith('keyof ')) return fieldsOf(source, type.slice(6))?.has(String(value)) ? [] : [`${at}: ${String(value)}`];
  const alias = /^\w+$/.test(type) && new RegExp(`type ${type} =([^;{]*);`).exec(source);
  if (alias) return misfits(source, alias[1].replace(/^\s*\|/, '').trim(), value, at);
  const fields = type.startsWith('{') ? fieldsOf(`interface Inline ${type}`, 'Inline') : fieldsOf(source, type);
  if (!fields?.size) return [`${at}: ${type} is no type of the page`];
  if (value === null || typeof value !== 'object' || Array.isArray(value)) return [`${at}: no ${type}`];
  return [
    ...Object.keys(value).filter((k) => !fields.has(k)).map((k) => `${at}.${k} is not typed`),
    ...[...fields].flatMap(([k, t]) => (k in value ? misfits(source, t, (value as Record<string, unknown>)[k], `${at}.${k}`) : [`${at}.${k} is not sent`])),
  ];
}

/** The members a C# record writes, by their names on the wire, and whether each may be null. Its primary constructor and what its body declares with `init`. */
export function recordOf(source: string, name: string): Map<string, boolean> | null {
  const plain = source.replace(/\/\/.*/g, '');
  const at = new RegExp(`record ${name}\\(`).exec(plain);
  if (!at) return null;
  const open = at.index + at[0].length - 1, given = between(plain, open), rest = plain.slice(open + given.length + 2);
  const ends = rest.search(/[;{]/), body = rest[ends] === '{' ? between(rest, ends) : '';
  const all = [...parts(given, ',').map((p) => /^(.*\S)\s+(\w+)(?:\s*=.*)?$/s.exec(p)!), ...body.matchAll(/public (?!static)([\w<>?.]+) (\w+) \{ get; init; \}()/g)];
  return new Map(all.map(([, type, member]) => [member[0].toLowerCase() + member.slice(1), type.endsWith('?')]));
}

/** The members of a union of texts, as the page types it. */
export const unionOf = (source: string, name: string): string[] | null => {
  const said = new RegExp(`type ${name} =([^;]*);`).exec(source);
  return said ? [...said[1].matchAll(/'([^']+)'/g)].map((m) => m[1]) : null;
};

/** The members of a C# enum as they go over the wire: small first letter, or the name a member carries itself (`oldNames` gives its text). */
export function enumOf(source: string, name: string, oldNames: Record<string, string> = {}): string[] | null {
  const at = new RegExp(`enum ${name}\\b[^{]*\\{`).exec(source);
  if (!at) return null;
  const body = source.slice(at.index + at[0].length, source.indexOf('}', at.index)).replace(/\/\*[\s\S]*?\*\/|\/\/.*/g, '');
  return [...body.matchAll(/(?:\[\s*JsonStringEnumMemberName\((?:OldNames\.(\w+)|"([^"]+)")\)\s*\]\s*)?\b([A-Z]\w*)\s*(?:=\s*\d+\s*)?(?:,|$|(?=\s*$))/g)]
    .map(([, old, text, member]) => (old ? oldNames[old] ?? `? ${old}` : text ?? member[0].toLowerCase() + member.slice(1)));
}
/** The constants of the core's table of old names. */
export const constants = (source: string): Record<string, string> => Object.fromEntries([...source.matchAll(/\b(\w+) = "([^"]*)"/g)].map((m) => [m[1], m[2]]));

export interface Route { method: string; path: string; pcOnly: boolean; opens: boolean; file: string }
/** The routes a C# file maps or declares, with what stands on them. */
export function routesOf(source: string, file: string): Route[] {
  const mapped = [...source.matchAll(/(PcOnlyRoute\(\s*app\.)?Map(Get|Post)\(\s*"([^"]+)"/g)];
  return [
    ...mapped.map((m, i) => ({
      method: m[2].toUpperCase(), path: m[3], pcOnly: !!m[1], file,
      opens: source.slice(m.index, mapped[i + 1]?.index).includes('new OpensWindow()'),
    })),
    ...[...source.matchAll(/new\("(\w+)", RouteMethod\.(Get|Post), "([^"]+)"\)( \{ OnThePc = )?/g)]
      .map((m) => ({ method: m[2].toUpperCase(), path: m[3], pcOnly: !!m[4], opens: false, file })),
  ];
}
/** Every C# file of the app and the plugins that holds a route's text. A new one is found by itself. */
export const routeFiles = (): [string, string][] =>
  ['src/WayPoint.App/', 'src/WayPoint.Plugins/'].flatMap((folder) => under(folder, /\.cs$/)).map((path): [string, string] => [path, file(path)])
    .filter(([, text]) => /"\/api\//.test(text));
/** The path of a route as a pattern: `{id}` is one part of it. */
export const matches = (route: string, url: string) => new RegExp(`^${route.replace(/\{[^}]+\}/g, '[^/]+')}$`).test(url.split('?')[0]);

/** What a file brings in, and from where. */
export const imports = (text: string) => [...text.matchAll(/(?:import|export)\s+(type\s+)?((?:[^;'"]*?)\s+from\s+)?['"]([^'"]+)['"]/g)]
  .map((m) => ({ type: !!m[1], names: m[2] ?? '', from: m[3] })).concat([...text.matchAll(/\bimport\(\s*['"]([^'"]+)['"]/g)].map((m) => ({ type: false, names: '', from: m[1] })));
/** The text without its comments. A text in quotes that holds two slashes stays whole. */
export const withoutComments = (text: string) => text.replace(/('(?:[^'\\\n]|\\.)*'|"(?:[^"\\\n]|\\.)*"|`(?:[^`\\]|\\.)*`)|\/\*[\s\S]*?\*\/|\/\/.*/g, (_, said) => said ?? '');
/** The files of a folder of the page, tests left out. A folder that is not there yet has none. */
export const pageFiles = (folder: string): [string, string][] => {
  try {
    return under(`src/web/src/${folder}`, /\.(tsx?|json|css)$/).filter((f) => !/\.test\.|\/testing\//.test(f)).map((f) => [f.slice('src/web/src/'.length), file(f)]);
  } catch { return []; }
};

/** What stands between the bracket at `from` and its own closing one. */
function between(text: string, from: number): string {
  let depth = 0;
  for (let i = from; i < text.length; i++) {
    if ('([{'.includes(text[i])) depth++;
    else if (')]}'.includes(text[i]) && --depth === 0) return text.slice(from + 1, i);
  }
  return text.slice(from + 1);
}
/** The text with everything inside brackets taken out, the brackets left. */
const flat = (text: string): string => {
  let depth = 0, out = '';
  for (const c of text) {
    if (')]}'.includes(c)) depth--;
    if (depth === 0) out += c;
    if ('([{'.includes(c)) depth++;
  }
  return out;
};
/**
 * Whether a C# file declares this type with this member: "Snapshot.Backup". Only the parameters of the record and its public properties
 * count: not a comment, a method, a type, a static or a value that has the name. A value written without a member is given as the text that writes it.
 */
export function declares(source: string, member: string | { text: string }): boolean {
  if (typeof member !== 'string') return withoutComments(source).includes(member.text);
  const [type, name] = member.split('.');
  // Strings go too: a bracket in one is none.
  const code = withoutComments(source).replace(/"(?:[^"\\\n]|\\.)*"|'(?:[^'\\\n]|\\.)+'/g, '""');
  return [...code.matchAll(new RegExp(`\\b(?:record|class|struct) ${type}\\b`, 'g'))].some((at) => {
    let i = at.index + at[0].length;
    if (code[i] === '(') {
      const parameters = between(code, i);
      if (flat(parameters).replace(/<[^()]*?>/g, '').split(',').some((p) => new RegExp(`\\s${name}\\s*(?:=|$)`).test(p))) return true;
      i += parameters.length + 2;
    }
    const opens = code.slice(i).search(/[{;]/) + i;
    return code[opens] === '{' && new RegExp(`\\bpublic (?![^;{}=()]*\\b(?:static|record|class|struct|enum|interface|event)\\b)[^;{}=()]*\\s${name}\\s*(?:\\{|=>)`).test(flat(between(code, opens)));
  });
}

/** What one press sends: the method, the address and what is in it. */
export interface Sent { id: PressId; method: string; url: string; body: unknown }
const table = Object.entries(presses) as unknown as [PressId, PressRow<unknown>][];
/** The presses that go to the core. */
export const sending = table.filter(([, r]) => r.send).map(([id]) => id);
/** Every press with each of its samples, sent into the air: nothing goes out. */
export async function sentByAll(): Promise<Sent[]> {
  const sent: Sent[] = [], real = globalThis.fetch;
  let id: PressId;
  globalThis.fetch = (async (url: string, init?: RequestInit) => {
    sent.push({ id, method: init?.method ?? 'GET', url, body: typeof init?.body === 'string' ? JSON.parse(init.body) : null });
    return Response.json({ token: null });
  }) as typeof fetch;
  try {
    for (id of sending) {
      const session = createSession({ socket: () => ({ onmessage: null, onclose: null, close() {} }), setTimeout: () => 0, clearTimeout: () => {} }, () => 'example.test');
      // The core is told of a press only where a PIN is set.
      Object.assign(session.getState().lock, { locked: false, pinSet: true });
      for (const args of argsOf(id)) await (presses[id] as unknown as PressRow<unknown>).send!(args, session);
      await new Promise((ok) => setTimeout(ok, 0));
      session.stop();
    }
  } finally { globalThis.fetch = real; }
  return sent;
}
