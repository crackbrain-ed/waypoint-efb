// node build.mjs <folder> <version>: makes the package for the sim's Community folder, <folder>/waypoint-efb-tablet, with
// exactly the files that package-files.json names. The bundler is the page's own, from src/web/node_modules.
import { copyFileSync, mkdirSync, readFileSync, rmSync, statSync, writeFileSync } from 'node:fs';
import { createRequire } from 'node:module';
import { dirname, join } from 'node:path';
import { fileURLToPath, pathToFileURL } from 'node:url';

const here = (path) => fileURLToPath(new URL(path, import.meta.url));
const { build, parseSync } = await import(pathToFileURL(createRequire(here('../src/web/package.json')).resolve('vite')).href);

export const FOLDER = 'waypoint-efb-tablet';
const APP = 'html_ui/efb_ui/efb_apps/WayPointApp';
const WAYPOINT = 'http://127.0.0.1:9317';

/** The parts of the tablet's library the app needs. The rest talks to the sim (settings, controls, timers) and stays out. */
const NEEDED = ['AppBootMode', 'AppSuspendMode', 'uid', 'Container', 'Efb', 'EfbApiVersion', 'App', 'isPromise', 'toPromise', 'AppView'];
/** What those parts say about the rest, for apps with pages of the library's own. wayPoint has none. */
const UNUSED = [
  ['props.appViewService || (props.bus ? new AppViewService(props.bus) : void 0)', 'void 0'],
  ['return /* @__PURE__ */ FSComponent.buildComponent(AppContainer, { appViewService: this.appViewService });', 'return null;'],
];

/** The library with the needed parts alone, word for word but for UNUSED. Another shape of it fails the build. */
export function needed(library) {
  const found = [];
  const parts = parseSync('index.js', library).program.body.flatMap((n) => {
    const names = n.type === 'VariableDeclaration' ? n.declarations.map((d) => d.id.name) : [n.id?.name];
    if (n.type !== 'ImportDeclaration' && !names.some((name) => NEEDED.includes(name))) return [];
    found.push(...names.filter(Boolean));
    return [library.slice(n.start, n.end)];
  });
  if ([...found].sort().join() !== [...NEEDED].sort().join()) throw new Error(`The tablet's library has another shape: ${found}`);
  return UNUSED.reduce((text, [was, is]) => {
    if (text.split(was).length !== 2) throw new Error(`The tablet's library no longer says: ${was}`);
    return text.replace(was, is);
  }, `${parts.join('\n')}\nexport { ${NEEDED.join(', ')} };`);
}

/** The app's script. The address is the program's own; only a test gives another. */
export async function script(waypoint = WAYPOINT) {
  const library = here('vendor/efb-api/dist/index.js');
  const { output } = await build({
    root: here('.'), configFile: false, envDir: false, publicDir: false, logLevel: 'warn',
    define: { __WAYPOINT__: JSON.stringify(waypoint) },
    resolve: { alias: { '@efb/efb-api': library } },
    plugins: [{ name: 'needed', transform: { filter: { id: /efb-api[\\/]dist[\\/]index\.js$/ }, handler: (code) => ({ code: needed(code), map: null }) } }],
    build: {
      write: false, target: 'es2017', minify: false, modulePreload: false,
      rolldownOptions: {
        input: here('app/WayPointApp.js'), external: ['@microsoft/msfs-sdk'],
        output: { format: 'iife', globals: { '@microsoft/msfs-sdk': 'msfssdk' } },
      },
    },
  });
  return output[0].code;
}

export async function buildPackage(to, version, waypoint = WAYPOINT) {
  const root = join(to, FOLDER), at = (name) => join(root, name);
  const made = {
    [`${APP}/WayPointApp.js`]: async (file) => writeFileSync(file, await script(waypoint)),
    [`${APP}/WayPointApp.css`]: (file) => copyFileSync(here('app/WayPointApp.css'), file),
    [`${APP}/Assets/app-icon.svg`]: (file) => copyFileSync(here('app/app-icon.svg'), file),
  };
  const { files } = JSON.parse(readFileSync(here('package-files.json'), 'utf8')).packages.find((p) => p.folder === FOLDER);
  const names = Object.keys(made);
  if ([...files].sort().join() !== ['manifest.json', 'layout.json', ...names].sort().join()) throw new Error(`package-files.json names other files than this build makes: ${files}`);

  rmSync(root, { recursive: true, force: true });
  for (const name of names) {
    mkdirSync(dirname(at(name)), { recursive: true });
    await made[name](at(name));
  }
  // The date as Windows counts it: steps of 100 ns since 1601.
  const content = names.map((name) => ({ name, is: statSync(at(name)) }))
    .map(({ name, is }) => ({ path: name, size: is.size, date: Number((BigInt(Math.floor(is.mtimeMs)) + 11644473600000n) * 10000n) }));
  const json = (name, value) => writeFileSync(at(name), JSON.stringify(value, null, 2));
  json('layout.json', { content });
  json('manifest.json', {
    dependencies: [], content_type: 'MISC', title: 'wayPoint', manufacturer: 'wayPoint', creator: 'wayPoint', package_version: version,
    minimum_game_version: '0.0.0', package_order_hint: 'NONE', release_notes: { neutral: { LastUpdate: '', OlderHistory: '' } },
    total_package_size: String(content.reduce((all, file) => all + file.size, 0)),
  });
  return root;
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  const [to, version] = process.argv.slice(2);
  if (!/^\d+(\.\d+){3}$/.test(version ?? '')) throw new Error('Usage: node build.mjs <folder> <version and build, such as 1.2.3.4>');
  console.log(await buildPackage(to, version));
}
