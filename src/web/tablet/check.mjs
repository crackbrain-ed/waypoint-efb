// Looks at what ships for the tablet, script and styles, against what its browser of 2017 knows (known.json).
// The last step of the build: `node tablet/check.mjs [folder]`. What that browser doesn't know fails it.
import { readdirSync, readFileSync, rmSync } from 'node:fs';
import { join, resolve } from 'node:path';
import { fileURLToPath } from 'node:url';
import postcss from 'postcss';
import { parseSync } from 'vite';
import { compounds, known, names, simples, split, styles, unknownIn, unknownMedia } from './convert.mjs';

const words = (s) => new Set(s.trim().split(/\s+/));

// The script's grammar

const ES5 = words(`ArrayExpression AssignmentExpression BinaryExpression BlockStatement BreakStatement CallExpression CatchClause ConditionalExpression ContinueStatement DebuggerStatement
  DoWhileStatement EmptyStatement ExpressionStatement ForInStatement ForStatement FunctionDeclaration FunctionExpression Identifier IfStatement LabeledStatement Literal LogicalExpression
  MemberExpression NewExpression ObjectExpression ParenthesizedExpression Program Property ReturnStatement SequenceExpression SwitchCase SwitchStatement ThisExpression ThrowStatement TryStatement
  UnaryExpression UpdateExpression VariableDeclaration VariableDeclarator WhileStatement WithStatement`);
const ES2015 = words(`ArrayPattern ArrowFunctionExpression AssignmentPattern ClassBody ClassDeclaration ClassExpression ForOfStatement MetaProperty MethodDefinition ObjectPattern RestElement SpreadElement
  Super TaggedTemplateExpression TemplateElement TemplateLiteral YieldExpression`);
const NEWER = words('** **= ?? ??= &&= ||=');

const nodes = (n) => Object.values(n).flat().filter((c) => typeof c?.type === 'string');
const inner = (n) => { while (n?.type === 'ParenthesizedExpression') n = n.expression; return n; };
/** The text a piece of script stands for, if it is one. */
const textOf = (n) => (n?.type === 'Literal' && typeof n.value === 'string' ? n.value : n?.type === 'TemplateLiteral' && !n.expressions.length ? n.quasis[0].value.cooked : undefined);

function newPattern(pattern, flags, es5) {
  if (/\(\?<[=!]/.test(pattern)) return 'a look behind in a regular expression';
  if (/\(\?<|\\k</.test(pattern)) return 'a named group in a regular expression';
  if (/\(\?[a-z-]+:/.test(pattern)) return 'flags inside a regular expression';
  if (/\\p\{/i.test(pattern) && /[uv]/.test(flags)) return '\\p{} in a regular expression';
  if ((es5 ? /[^gim]/ : /[^gimuy]/).test(flags)) return `the flags "${flags}" of a regular expression`;
}
/** What of a node is newer than the grammar asked for. */
export function newSyntax(n, src, es5) {
  if (!ES5.has(n.type) && (es5 || !ES2015.has(n.type))) return n.type;
  if (n.async || n.await) return 'async';
  if (NEWER.has(n.operator)) return n.operator;
  // A comma after the last argument leaves no trace in the tree.
  const last = (n.arguments ?? n.params)?.at(-1), end = n.type === 'NewExpression' || n.type === 'CallExpression' ? n.end : n.body?.start;
  if (last && end && /^[\s)]*,/.test(src.slice(last.end, end).replace(/\/\*[^]*?\*\/|\/\/.*/g, ''))) return 'a comma after the last argument';
  if (es5 && (n.generator || n.shorthand || n.method || n.type === 'Property' && n.computed || /^(let|const|using)$/.test(n.kind))) return 'a word of ES2015';
  if (n.type === 'VariableDeclaration' && !/^(var|let|const)$/.test(n.kind)) return n.kind;
  if (n.type === 'CatchClause' && !n.param) return 'a catch without its error';
  if (n.type === 'ObjectExpression' && n.properties.some((p) => p.type === 'SpreadElement') || n.type === 'ObjectPattern' && n.properties.some((p) => p.type === 'RestElement')) return '... in an object';
  if (n.type === 'MetaProperty' && n.meta.name === 'import') return 'import.meta';
  if (n.type !== 'Literal') return undefined;
  if (n.regex) return newPattern(n.regex.pattern, n.regex.flags, es5);
  if (n.bigint) return 'a BigInt';
  if (typeof n.value === 'number' && (/_/.test(n.raw) || es5 && /^0[bo]/i.test(n.raw))) return 'a number written the new way';
  if (typeof n.value === 'string' && (/[\u2028\u2029]/.test(n.raw) || es5 && /\\u\{/.test(n.raw))) return 'a text written the new way';
}

// The script's names

const GLOBALS = names(known.script.globals), LACKS = names(known.script.lacks), NEVER = names(known.script.never), TEXTS = names(known.script.neverText);
const WINDOW = /^(window|self|globalThis)$/;
const isFunction = (n) => /Function/.test(n.type);

/** What the filler adds, as known.json writes it: `flat` for everything called .flat, `Object.hasOwn`, `Intl`. */
export function filled(filler) {
  const found = new Set();
  const look = (n) => {
    if (n.type === 'CallExpression' && /^(add|put)$/.test(n.callee.name) && n.arguments.length === 3) {
      const [on, name] = [filler.slice(n.arguments[0].start, n.arguments[0].end), textOf(n.arguments[1])];
      found.add(on === 'window' ? name : on.endsWith('.prototype') ? `.${name}` : `${on.replace('window.', '')}.${name}`);
    }
    nodes(n).forEach(look);
  };
  look(parseSync('filler.js', filler, { sourceType: 'script', lang: 'js' }).program);
  return found;
}

/** Everything a part of the script does with a name that browser lacks: [name, place]. */
function lacking(program, added) {
  const found = [], looked = new WeakSet();
  let scopes = [];

  // What a function, or the whole script, declares.
  const bind = (p, into) => {
    if (p?.type === 'Identifier') into.add(p.name);
    else if (p) (p.type === 'AssignmentPattern' ? [p.left] : p.type === 'Property' ? [p.value] : /Pattern$|^RestElement$/.test(p.type) ? nodes(p) : []).forEach((c) => bind(c, into));
  };
  const declared = (n, into) => {
    for (const c of nodes(n)) {
      if (c.type === 'VariableDeclarator') bind(c.id, into);
      else if (/^(Function|Class)Declaration$/.test(c.type)) bind(c.id, into);
      else if (c.type === 'CatchClause') bind(c.param, into);
      if (!isFunction(c)) declared(c, into);
    }
    return into;
  };

  const global = (name) => (NEVER.has(name) || !GLOBALS.has(name) && !added.has(name) ? name : undefined);
  /** The name of known.json for an identifier or a member, if that browser lacks it. */
  const lack = (n) => {
    if (n?.type === 'Identifier') return scopes.some((s) => s.has(n.name)) ? undefined : global(n.name);
    if (n?.type !== 'MemberExpression') return undefined;
    const name = n.computed ? textOf(inner(n.property)) : n.property.name, on = inner(n.object).name;
    if (name === undefined) return undefined;
    return WINDOW.test(on) ? global(name) : [`${on}.${name}`, `.${name}`].find((x) => LACKS.has(x) && !added.has(x));
  };

  // A name behind a guard is fine: where the script is sure it is there, or where a failure is caught.
  const both = (a, b) => new Set([...a, ...b]), shared = (a, b) => new Set([...a].filter((x) => b.has(x)));
  const nothing = (n) => n?.type === 'Identifier' && n.name === 'undefined' || n?.type === 'Literal' && n.value === null && !n.regex || n?.type === 'UnaryExpression' && n.operator === 'void';
  const one = (name) => new Set(name ? [name] : []);
  /** The names that are there when a test comes out true, or false. */
  const there = (test, yes) => {
    const n = inner(test);
    if (n.type === 'MemberExpression') return yes ? one(lack(n)) : new Set();
    if (n.type === 'UnaryExpression' && n.operator === '!') return there(n.argument, !yes);
    if (n.type === 'SequenceExpression') return there(n.expressions.at(-1), yes);
    if (n.type === 'AssignmentExpression' && n.operator === '=') return there(n.right, yes);
    if (n.type === 'LogicalExpression') return ((n.operator === '&&') === yes ? both : shared)(there(n.left, yes), there(n.right, yes));
    if (n.type !== 'BinaryExpression') return new Set();
    const [a, b] = [inner(n.left), inner(n.right)];
    if (n.operator === 'in') return yes && textOf(a) ? new Set([textOf(a), `.${textOf(a)}`]) : new Set();
    const equal = /^===?$/.test(n.operator), other = /^!==?$/.test(n.operator);
    for (const [of, by] of [[a, b], [b, a]]) {
      if (of.type === 'UnaryExpression' && of.operator === 'typeof' && textOf(by) !== undefined) {
        // `typeof x < 'u'` is the short way to write `typeof x !== 'undefined'`.
        const is = equal || other ? (textOf(by) === 'undefined') !== equal : textOf(by) === 'u' && of === a && /^[<>]$/.test(n.operator) ? n.operator === '<' : undefined;
        return is === yes ? one(lack(inner(of.argument))) : new Set();
      }
      if ((equal || other) && nothing(by)) return other === yes ? there(of, true) : new Set();
    }
    return new Set();
  };
  /** A test only reads: a name that is missing is then undefined. */
  const reads = (test) => {
    const n = inner(test);
    if (n.type === 'MemberExpression') looked.add(n);
    else if (n.type === 'UnaryExpression') reads(n.argument);
    else if (n.type === 'LogicalExpression' || n.type === 'BinaryExpression' && /^([!=]==?|[<>])$/.test(n.operator)) { reads(n.left); reads(n.right); }
    else if (n.type === 'AssignmentExpression') reads(n.right);
    else if (n.type === 'SequenceExpression') reads(n.expressions.at(-1));
  };
  const leaves = (n) => /^(Return|Throw|Continue|Break)Statement$/.test((n.type === 'BlockStatement' ? n.body.at(-1) : n)?.type);

  const walk = (n, sure, caught) => {
    const go = (c, more) => { if (c) walk(c, more ? both(sure, more) : sure, caught); };
    if (isFunction(n)) {
      const own = new Set(['arguments']);
      bind(n.id, own);
      n.params.forEach((p) => bind(p, own));
      scopes = [...scopes, declared(n, own)];
      // What a function does later is not caught by the try around it.
      [...n.params, n.body].forEach((c) => walk(c, sure, false));
      scopes = scopes.slice(0, -1);
      return;
    }
    const text = textOf(n), name = lack(n);
    if (TEXTS.has(text)) found.push([text, n]);
    if (/<dialog\b/i.test(text)) found.push(['<dialog>', n]);
    if (/<[^>]*_blank/.test(text)) found.push(['_blank', n]);
    if (name && !looked.has(n) && (NEVER.has(name) || !sure.has(name) && !caught)) found.push([name, n]);
    switch (n.type) {
      case 'IfStatement': case 'ConditionalExpression':
        reads(n.test); go(n.test); go(n.consequent, there(n.test, true)); go(n.alternate, there(n.test, false));
        return;
      case 'LogicalExpression':
        reads(n.left); go(n.left); go(n.right, there(n.left, n.operator === '&&'));
        return;
      case 'BlockStatement': case 'Program': case 'SwitchCase': {
        if (n.test) go(n.test);
        let more = new Set();
        for (const c of n.type === 'SwitchCase' ? n.consequent : n.body) {
          go(c, more);
          if (c.type === 'IfStatement' && !c.alternate && leaves(c.consequent)) more = both(more, there(c.test, false));
        }
        return;
      }
      case 'TryStatement':
        walk(n.block, sure, caught || !!n.handler); go(n.handler); go(n.finalizer);
        return;
      case 'UnaryExpression':
        if (n.operator === 'typeof' || n.operator === '!') reads(n);
        if (n.operator !== 'typeof' || inner(n.argument).type !== 'Identifier') go(n.argument);
        return;
      case 'BinaryExpression': reads(n); break;
      case 'MemberExpression':
        // `window.x` is named as a whole.
        if (!WINDOW.test(inner(n.object).name)) go(n.object);
        if (n.computed) go(n.property);
        return;
      case 'AssignmentExpression':
        // Setting a name is no use of it.
        if (n.left.type === 'MemberExpression') looked.add(n.left);
        break;
      case 'Property': case 'MethodDefinition':
        if (n.computed) go(n.key);
        go(n.value);
        return;
      case 'LabeledStatement': go(n.body); return;
      case 'BreakStatement': case 'ContinueStatement': case 'MetaProperty': return;
      case 'CallExpression': case 'NewExpression':
        if (textOf(n.arguments[0])?.toLowerCase() === 'dialog' && (n.arguments.length > 1 || /createElement$/.test(n.callee.property?.name))) found.push(['<dialog>', n]);
        break;
      default:
    }
    nodes(n).forEach((c) => go(c));
  };
  scopes = [declared(program, new Set())];
  walk(program, new Set(), false);
  return found;
}

/**
 * What is wrong with one script. `added` is what the filler adds. `exceptions` are those of known.json: each is a name the
 * script may use, and one the script no longer uses, or uses another number of times, is wrong too.
 */
export function wrongInScript(src, { es5 = false, added = new Set(), exceptions = [] } = {}) {
  const { program, errors } = parseSync('script.js', src, { sourceType: 'script', lang: 'js' });
  if (errors.length) return errors.map((e) => `it can't be read: ${e.message}`);
  const wrong = [], near = (n) => `\n    ${src.slice(Math.max(0, n.start - 60), n.start + 80).replace(/\s+/g, ' ').trim()}`;
  const syntax = (n) => {
    const made = /^(New|Call)Expression$/.test(n.type) && n.callee.name === 'RegExp' && textOf(n.arguments[0]);
    const what = newSyntax(n, src, es5) ?? (made ? newPattern(made, textOf(n.arguments[1]) ?? '', es5) : undefined);
    if (what) wrong.push(`${what} is newer than ${es5 ? 'ES5' : 'ES2015'}${near(n)}`);
    nodes(n).forEach(syntax);
  };
  syntax(program);
  const found = lacking(program, added), used = (name) => found.filter(([x]) => x === name).length;
  for (const [name, n] of found) if (!exceptions.some((e) => e.name === name)) wrong.push(`${name} is not listed as known to that browser${near(n)}`);
  for (const { name, uses } of exceptions) {
    if (!used(name)) wrong.push(`${name} is no longer used: take its exception out of known.json`);
    else if (uses !== undefined && used(name) !== uses) wrong.push(`${name} is used ${used(name)} times, its exception in known.json is for ${uses}`);
  }
  return wrong;
}

// The styles

/** What of a list of selectors that browser doesn't know. One such selector takes the whole list with it. */
function unknownSelector(list) {
  const each = split(list);
  const of = (selector) => compounds(selector).flatMap(([, c]) => simples(c)).flatMap((part) => {
    const [, name, arg = ''] = /^::?([\w-]+)(?:\((.*)\))?$/s.exec(part) ?? [];
    if (!name) return [];
    if (name === 'not') return split(arg).length > 1 || compounds(arg).length > 1 ? [':not() with more than one thing'] : of(arg);
    if (styles.alone.has(name) || /^-(webkit|moz)-/.test(name)) return each.length > 1 ? [`${part} in a list`] : [];
    return styles.pseudo.has(name) && !/\bof\b/.test(arg) ? [] : [part];
  });
  return each.flatMap(of);
}

export function wrongInStyles(css) {
  const wrong = [];
  postcss.parse(css).walk((node) => {
    const around = node.type === 'decl' ? node.parent.parent : node.parent, at = around?.type === 'atrule' ? `@${around.name} ${around.params} { ` : '', frames = /keyframes$/.test(node.parent.name);
    const no = (list, place) => list.forEach((what) => wrong.push(`${what} is not known to that browser\n    ${at}${place}, line ${node.source.start.line}`));
    if (node.type === 'decl') no(unknownIn(node), `${node.parent.selector ?? ''} { ${node.prop}: ${node.value} }`);
    else if (node.type === 'atrule') no(styles.atRules.has(node.name) ? node.name === 'media' ? unknownMedia(node.params) : [] : [`@${node.name}`], `@${node.name} ${node.params}`);
    else if (node.type === 'rule') no([...(frames ? [] : unknownSelector(node.selector)), ...(node.parent.type === 'rule' ? ['a rule in a rule'] : [])], node.selector);
  });
  return wrong;
}

/** The selectors the build gave to the helper: it asks the browser for them. */
export function wrongInHelper(src) {
  const page = JSON.parse(/var page = (\{.*\});/.exec(src)[1]);
  const all = [...page.marks.flatMap(([, base, ways]) => [base, ...(ways ?? []).flatMap(([whole, steps]) => [whole, ...steps.map(([, step]) => step)])]), ...page.boxes.flatMap(([, inside, around]) => [inside, around]), page.still];
  return all.filter(Boolean).flatMap((s) => unknownSelector(s).map((what) => `${what} is not known to that browser\n    asked for by the helper: ${s}`));
}

/** What is wrong in a folder the build made for the tablet, by file. */
export function wrongIn(folder) {
  const files = readdirSync(join(folder, 'assets')).filter((f) => /\.(js|css)$/.test(f)), read = (f) => readFileSync(join(folder, 'assets', f), 'utf8');
  const filler = files.find((f) => f.startsWith('filler-'));
  if (!filler || !files.some((f) => f.startsWith('helper-')) || !files.some((f) => f.startsWith('index-') && f.endsWith('.js')) || !files.some((f) => f.endsWith('.css'))) return ['the filler, the helper, the page\'s script or its styles are missing'];
  const added = filled(read(filler));
  return files.flatMap((f) => {
    const src = read(f), es5 = /^(filler|helper)-/.test(f);
    const wrong = f.endsWith('.css') ? wrongInStyles(src)
      : [...wrongInScript(src, { es5, added, exceptions: es5 ? [] : known.script.exceptions }), ...(f.startsWith('helper-') ? wrongInHelper(src) : [])];
    return wrong.map((w) => `${f}: ${w}`);
  });
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const folder = resolve(process.argv[2] ?? fileURLToPath(new URL('../dist/tablet', import.meta.url)));
  let wrong;
  try { wrong = wrongIn(folder); } catch (e) { wrong = [`the check could not read it: ${e.stack}`]; }
  if (wrong.length) {
    console.error(`The tablet's browser doesn't know this. Write it another way, or show in tablet/known.json where it is known from:\n${wrong.map((w) => `  - ${w}`).join('\n')}`);
    // The .NET build takes a page that is there for a finished one.
    rmSync(join(folder, 'index.html'), { force: true });
    process.exitCode = 1;
  } else console.log(`${folder}: nothing the tablet's browser doesn't know`);
}
