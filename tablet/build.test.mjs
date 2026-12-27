import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { mkdirSync, mkdtempSync, readdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { homedir, tmpdir, userInfo } from 'node:os';
import { join } from 'node:path';
import { after, test } from 'node:test';
import { fileURLToPath, pathToFileURL } from 'node:url';
import { LOOKS, TONES } from './app/cards.js';
import { buildPackages, cardIcons, definition, needed } from './build.mjs';

const at = (path) => new URL(path, import.meta.url), read = (path) => readFileSync(at(path), 'utf8');
const web = createRequire(fileURLToPath(at('../src/web/package.json')));
const { parseSync } = await import(pathToFileURL(web.resolve('vite')).href);
const { newSyntax } = await import(at('../src/web/tablet/check.mjs').href);

const temp = mkdtempSync(join(tmpdir(), 'waypoint-tablet-'));
after(() => rmSync(temp, { recursive: true, force: true }));
// A file of an older build is not carried along.
const { packages } = JSON.parse(read('package-files.json'));
for (const { folder } of packages) {
  mkdirSync(join(temp, folder));
  writeFileSync(join(temp, folder, 'old.js'), 'old');
}
const roots = await buildPackages(temp, '1.2.3.4');
const listIn = (root) => readdirSync(root, { recursive: true, withFileTypes: true }).filter((f) => f.isFile())
  .map((f) => join(f.parentPath, f.name).slice(root.length + 1).replaceAll('\\', '/')).sort();
const [made, bar] = roots;
const text = (name) => readFileSync(join(made, name), 'utf8');
const APP = 'html_ui/efb_ui/efb_apps/WayPointApp/', PANEL = 'html_ui/InGamePanels/WayPoint/WayPointPanel';
const inBar = (name) => readFileSync(join(bar, name), 'utf8');

test('risk 4: each package holds exactly the files of its list', () => {
  assert.deepEqual(roots, packages.map((p) => join(temp, p.folder)));
  packages.forEach((p, i) => assert.deepEqual(listIn(roots[i]), [...p.files].sort()));
});

test('risk 4: no file names this PC or who built it', () => {
  const { username } = userInfo();
  for (const [root, name] of roots.flatMap((r) => listIn(r).map((f) => [r, f]))) {
    const all = readFileSync(join(root, name), 'latin1').toLowerCase();
    for (const word of [username, homedir(), temp, fileURLToPath(at('..'))]) {
      for (const way of [word, word.replaceAll('\\', '/'), word.replaceAll('\\', '\\\\')]) assert.ok(!all.includes(way.toLowerCase()), `${name} holds a name or a path of this PC`);
    }
    assert.doesNotMatch(all, /\b[a-z]:[\\/]|\/users\/|\\users\\|file:\/\//, name);
  }
});

test('the layout names each file with its size and date, the manifest wayPoint and the version', () => {
  for (const root of roots) {
    const text = (name) => readFileSync(join(root, name), 'utf8');
    const { content } = JSON.parse(text('layout.json'));
    assert.deepEqual(content.map((f) => f.path).sort(), listIn(root).filter((f) => f.includes('/')));
    for (const file of content) {
      const is = statSync(join(root, file.path));
      assert.equal(file.size, is.size);
      assert.ok(Math.abs((file.date / 1e4 - 11644473600000) - is.mtimeMs) < 2, file.path);
    }
    const manifest = JSON.parse(text('manifest.json'));
    assert.deepEqual([manifest.creator, manifest.manufacturer, manifest.title, manifest.package_version], ['wayPoint', 'wayPoint', 'wayPoint', '1.2.3.4']);
    assert.equal(manifest.total_package_size, String(content.reduce((all, f) => all + f.size, 0)));
  }
});

test('each icon is one or more filled shapes with a size, and nothing the sim may not draw', () => {
  for (const icon of [text(`${APP}Assets/app-icon.svg`), inBar('html_ui/icons/toolbar/ICON_TOOLBAR_WAYPOINT.svg')]) assert.match(icon.trim(), /^<svg xmlns="http:\/\/www\.w3\.org\/2000\/svg" width="(\d+)" height="\1" viewBox="0 0 \1 \1">(<path fill="#fff"( fill-rule="evenodd")? d="[MLHVZ\d. ]+"\/>)+<\/svg>$/);
});

for (const [name, script, own] of [['app', text(`${APP}WayPointApp.js`), ['coui://html_ui/efb_ui/efb_apps/WayPointApp']], ['panel', inBar(`${PANEL}.js`), []]]) test(`the ${name}'s script is ES2017, and knows no address but wayPoint's own`, () => {
  const { program, errors } = parseSync('WayPointApp.js', script, { sourceType: 'script', lang: 'js' });
  assert.deepEqual(errors, []);
  const since2015 = new Set(['async', 'AwaitExpression', '**', '**=', 'a comma after the last argument']), late = [];
  const look = (n) => {
    const is = newSyntax(n, script);
    if (is && !since2015.has(is)) late.push(is);
    Object.values(n).flat().filter((c) => typeof c?.type === 'string').forEach(look);
  };
  look(program);
  assert.deepEqual(late, []);
  // That browser reads `!await x` wrongly.
  assert.doesNotMatch(script, /!\s*\(?await\b/);
  assert.deepEqual(script.match(/\w+:\/\/[^"'`\s]*/g).sort().reverse(), [...(name === 'app' ? ['http://127.0.0.1:9317'] : []), 'http://127.0.0.1:9317', ...own]);
  assert.deepEqual([...new Set(script.match(/\d+\.\d+\.\d+\.\d+/g))], ['127.0.0.1']);
  assert.equal(script.split('/tablet/cards').length, name === 'app' ? 2 : 1, 'the app alone asks for the cards');
  assert.match(script, /PAGE = `\$\{WAYPOINT\}\/tablet\/`;\s+var HERE = `\$\{WAYPOINT\}\/tablet\/here`;/);
  assert.doesNotMatch(name === 'app' ? text(`${APP}WayPointApp.css`) : inBar(`${PANEL}.css`), /url\(|@import/);
});

test('each kind of card has a picture of its own colour, drawn in and never fetched; an icon drawn another way stops the build', () => {
  const icons = cardIcons();
  assert.deepEqual(Object.keys(icons), Object.keys(LOOKS));
  for (const [look, [, tone]] of Object.entries(LOOKS)) {
    const drawing = Buffer.from(icons[look], 'base64').toString('utf8');
    assert.match(drawing, new RegExp(`^<svg xmlns="http://www\\.w3\\.org/2000/svg" width="24" height="24" viewBox="0 0 24 24" fill="none" stroke="${TONES[tone][0]}" stroke-width="1\\.8"[^>]*>.*</svg>$`), look);
    assert.doesNotMatch(drawing, /currentColor|href|url\(|<script|\son\w+=/, look);
    assert.ok(text(`${APP}WayPointApp.js`).includes(icons[look]), look);
  }
  const folder = join(temp, 'icons');
  mkdirSync(folder);
  for (const [name] of Object.values(LOOKS)) writeFileSync(join(folder, `${name}.svg`), '<svg stroke="red"></svg>');
  assert.throws(() => cardIcons(folder), /not drawn as the other/);
});

test('the panel\'s page loads the sim\'s own files it was seen to need, wayPoint\'s two, and nothing else', () => {
  const page = inBar(`${PANEL}.html`);
  assert.deepEqual([...page.matchAll(/(?:src|href)="([^"]*)"/g)].map((m) => m[1]), ['/SCSS/common.css', 'WayPointPanel.css', '/JS/coherent.js', '/JS/common.js',
    '/JS/dataStorage.js', '/JS/buttons.js', '/JS/Services/ToolBarPanels.js', '/templates/ingameUi/ingameUi.html', '/templates/ingameUiHeader/ingameUiHeader.html',
    '/templates/NewPushButton/NewPushButton.html', 'WayPointPanel.js']);
  assert.equal(page.match(/<script/g).length, page.match(/<script type="text\/javascript" src="[^"]+"><\/script>/g).length, 'no script in the page itself');
  assert.doesNotMatch(page, /:\/\/|\son\w+=|<iframe|<object|<embed|style=/i);
});

test('the panel\'s definition is the file that was seen in the sim; another one stops the build', () => {
  const file = fileURLToPath(at('panel/waypoint-toolbar.spb')), bytes = readFileSync(file);
  assert.deepEqual(readFileSync(join(bar, 'InGamePanels/waypoint-toolbar.spb')), bytes);
  assert.ok(read('panel/README.md').includes(createHash('sha256').update(bytes).digest('hex')));
  bytes[bytes.length - 1] ^= 1;
  writeFileSync(join(temp, 'other.spb'), bytes);
  assert.throws(() => definition(join(temp, 'other.spb')), /not the file/);
  // Its page and its icon are the package's.
  const said = read('panel/source/PackageSources/waypoint-toolbar.xml');
  assert.match(said, /id="PANEL_WAYPOINT_EFB"[^>]* url="html_UI\/InGamePanels\/WayPoint\/WayPointPanel\.html"[^>]* icon="ICON_TOOLBAR_WAYPOINT"/);
  assert.match(inBar(`${PANEL}.html`), /panel-id="PANEL_WAYPOINT_EFB"/);
});

test('risk 5: the tablet\'s library is its makers\' own, by the checksum beside it', () => {
  const folder = at('vendor/efb-api/'), sums = Object.fromEntries([...readFileSync(new URL('README.md', folder), 'utf8').matchAll(/^\| `(\S+)` \| `([\da-f]{64})` \|$/gm)].map(([, file, sum]) => [file, sum]));
  const there = readdirSync(folder, { recursive: true, withFileTypes: true }).filter((f) => f.isFile() && !/^(README\.md|\.gitattributes)$/.test(f.name))
    .map((f) => join(f.parentPath, f.name).slice(fileURLToPath(folder).length).replaceAll('\\', '/'));
  assert.deepEqual(Object.fromEntries(there.map((f) => [f, createHash('sha256').update(readFileSync(new URL(f, folder))).digest('hex')])), sums);
  const { version, license } = JSON.parse(readFileSync(new URL('package.json', folder), 'utf8'));
  assert.deepEqual([version, license], ['1.0.3', 'MIT']);
  assert.ok(/^\| @efb\/efb-api \| 1\.0\.3 \|.*\| MIT/m.test(read('../THIRD-PARTY-NOTICES.md')), 'the notices name it');
});

test('a library of another shape stops the build', () => {
  const library = read('vendor/efb-api/dist/index.js');
  assert.throws(() => needed(library.replace('class AppView ', 'class OtherView ')), /another shape/);
  assert.throws(() => needed(library.replace('new AppViewService(props.bus)', 'new AppViewService(props)')), /no longer says/);
});
