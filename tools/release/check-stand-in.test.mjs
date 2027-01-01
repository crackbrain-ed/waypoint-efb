// The stand-in for SimConnect never gets into a release: check-stand-in.ps1 and pack.ps1 are run for real on made-up folders.
import assert from 'node:assert/strict';
import { createHash } from 'node:crypto';
import { spawnSync } from 'node:child_process';
import { copyFileSync, existsSync, mkdirSync, mkdtempSync, readFileSync, readdirSync, rmSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { delimiter, dirname, join } from 'node:path';
import { describe, test } from 'node:test';
import { fileURLToPath } from 'node:url';

const ROOT = fileURLToPath(new URL('../../', import.meta.url));
const CHECK = join(ROOT, 'tools/release/check-stand-in.ps1');
const PROJECT = 'tests/WayPoint.SimStandIn/WayPoint.SimStandIn.csproj';
const read = (path) => readFileSync(join(ROOT, path), 'utf8').replaceAll('\r\n', '\n');
const MARK = read(PROJECT).match(/<StandInMark>(.+)<\/StandInMark>/)[1];
const LIBRARIES = ['Microsoft.FlightSimulator.SimConnect.dll', 'SimConnect.dll'];
const windows = { skip: process.platform === 'win32' ? false : 'runs Windows PowerShell' };

function put(root, files) {
  for (const [name, content] of Object.entries(files)) {
    mkdirSync(dirname(join(root, name)), { recursive: true });
    writeFileSync(join(root, name), content);
  }
}

function folder(t, files) {
  const made = mkdtempSync(join(tmpdir(), 'wp-stand-in-'));
  t.after(() => rmSync(made, { recursive: true, force: true }));
  put(made, files);
  return made;
}

const clean = () => Object.fromEntries(LIBRARIES.map((name) => [name, Buffer.from([0x4d, 0x5a, 0, 1, 2, 0xff])]));

function powershell(args, env = process.env) {
  const run = spawnSync('powershell', ['-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', ...args], { encoding: 'utf8', env });
  // The console breaks long messages over lines.
  return { status: run.status, said: `${run.stdout}${run.stderr}`.replace(/\s+/g, '') };
}
const check = (path) => powershell(['-File', CHECK, '-Folder', path]);

function refused(run, ...words) {
  assert.notEqual(run.status, 0, run.said);
  for (const word of words) assert.ok(run.said.includes(word.replace(/\s+/g, '')), `${word} is not in: ${run.said}`);
}

describe('the check of the folder to be packed', windows, () => {
  const around = (bytes) => Buffer.concat([Buffer.from([0x4d, 0x5a, 0, 0xff, 0x80]), bytes, Buffer.from([0, 0xfe])]);
  for (const [name, bytes] of [
    ['UTF-8', Buffer.from(MARK, 'utf8')],
    ['UTF-16', Buffer.from(MARK, 'utf16le')],
  ]) {
    test(`R1: the mark as ${name} is refused in a renamed file in a subfolder`, (t) => {
      refused(check(folder(t, { ...clean(), 'some/sub [1]/picture.png': around(bytes) })), 'stand-in', 'picture.png');
    });
  }

  test('R1: a hidden file with the mark is refused', (t) => {
    const path = folder(t, { ...clean(), 'hidden.bin': MARK });
    assert.equal(spawnSync('attrib', ['+h', join(path, 'hidden.bin')]).status, 0);
    refused(check(path), 'stand-in', 'hidden.bin');
  });

  test('R1: without a usable mark every folder is refused', (t) => {
    for (const broken of ['', '<StandInMark> </StandInMark>', '<StandInMark>x</StandInMark>']) {
      const root = folder(t, { [PROJECT]: `<Project><PropertyGroup>${broken}</PropertyGroup></Project>`, 'tools/release/check-stand-in.ps1': readFileSync(CHECK) });
      refused(powershell(['-File', join(root, 'tools/release/check-stand-in.ps1'), '-Folder', folder(t, clean())]), 'No usable <StandInMark>');
    }
  });

  test('R2: a clean folder with both libraries passes', (t) => {
    const run = check(folder(t, { ...clean(), 'wwwroot/index.html': '<!doctype html>', 'empty.txt': '' }));
    assert.equal(run.status, 0, run.said);
  });

  for (const missing of LIBRARIES) {
    test(`R2: a folder without ${missing} is refused`, (t) => {
      const files = clean();
      delete files[missing];
      // In a subfolder it is of no use to the program.
      files[`sub/${missing}`] = 'x';
      refused(check(folder(t, files)), `${missing} is missing`);
    });
  }

  test('R2: a file that cannot be read is refused', (t) => {
    const path = folder(t, { ...clean(), 'held.bin': 'x' });
    const run = powershell(['-Command',
      `$held = [IO.File]::Open('${join(path, 'held.bin')}', 'Open', 'Read', 'None'); try { & '${CHECK}' -Folder '${path}' } catch { "$_"; exit 1 } finally { $held.Dispose() }`]);
    refused(run, 'held.bin');
  });
});

describe('pack.ps1', () => {
  /** The script in a made-up repository, with a dotnet and a vpk that only write what they were asked for. */
  function pack(t, planted = {}, [version, build] = ['9.9.9', 1]) {
    const root = folder(t, {
      'Directory.Build.props': `<Project><PropertyGroup><Version>${version}</Version><WayPointBuild>${build}</WayPointBuild></PropertyGroup></Project>`,
      'THIRD-PARTY-NOTICES.md': 'notices',
      LICENSE: 'licence',
      'tests/fixtures/example-flight.jsonl': '{}',
      [PROJECT]: read(PROJECT),
      'published/WayPoint.CloseHelper.exe': 'helper',
      'published/WayPoint.App.dll': `..${createHash('sha256').update('helper').digest('hex')}..`,
      'published/SimConnect.dll': 'x',
      'published/Microsoft.FlightSimulator.SimConnect.dll': 'x',
      'bin/dotnet.cmd': '@xcopy /e /i /q /y "%~dp0..\\published" "%~dp0..\\tools\\release\\out\\publish" >nul\r\n',
      'bin/vpk.cmd': '@echo %*> "%~dp0..\\vpk-called"\r\n@echo x> "%~dp0..\\tools\\release\\out\\wayPointEFB-win-Setup.exe"\r\n@echo x> "%~dp0..\\tools\\release\\out\\wayPointEFB-win-Portable.zip"\r\n',
      ...Object.fromEntries(['wwwroot/index.html', 'tablet-package/waypoint-efb-tablet/manifest.json', 'tablet-package/waypoint-toolbar/manifest.json']
        .map((name) => [`src/WayPoint.App/bin/Release/net10.0-windows/win-x64/${name}`, 'x'])),
      ...planted,
    });
    mkdirSync(join(root, 'tools/release'), { recursive: true });
    for (const name of ['pack.ps1', 'check-stand-in.ps1']) copyFileSync(join(ROOT, 'tools/release', name), join(root, 'tools/release', name));
    const path = Object.keys(process.env).find((name) => name.toUpperCase() === 'PATH');
    const run = powershell(['-File', join(root, 'tools/release/pack.ps1')], { ...process.env, [path]: `${join(root, 'bin')}${delimiter}${process.env[path]}` });
    const written = (path) => (existsSync(join(root, path)) ? readFileSync(join(root, path), 'utf8') : null), called = written('vpk-called');
    return { ...run, packed: called !== null, number: /--packVersion (\S+)/.exec(called)?.[1], latest: written('tools/release/out/latest.json') };
  }

  test('R3: a clean folder reaches vpk', windows, (t) => {
    const run = pack(t);
    assert.ok(run.packed, run.said);
  });

  for (const [version, build, number, latest] of [
    ['1.0.22', 3, '1.0.2203', '{"version":"1.0.2203"}'],
    ['1.0.22', 4, '1.0.2204', '{"version":"1.0.2204"}'],
    ['1.0.23', 1, '1.0.2301', '{"version":"1.0.23","build":1}'],
    ['1.1.0', 12, '1.1.12', '{"version":"1.1.0","build":12}'],
    ['1.0.999', 99, '1.0.99999', '{"version":"1.0.999","build":99}'],
  ]) {
    test(`${version} build ${build} is packed as ${number}`, windows, (t) => {
      const run = pack(t, {}, [version, build]);
      assert.equal(run.status, 0, run.said);
      assert.deepEqual([run.number, run.latest], [number, latest]);
    });
  }

  for (const [version, build, said, planted] of [
    ['1.0.22', 100, '1 to 99'], ['1.0.22', 0, '1 to 99'], ['1.0.1000', 1, '999'],
    ['1.0.22', 3, '1.0.2203 is already packed', { 'tools/release/out/wayPointEFB-1.0.2203-full.nupkg': 'x' }],
  ]) {
    test(`${version} build ${build} is not packed: ${said}`, windows, (t) => {
      const run = pack(t, planted, [version, build]);
      refused(run, said);
      assert.equal(run.packed, false);
    });
  }

  for (const [name, place] of [
    ['published with the program', 'published/other.dll'],
    ['in the last file copied in', 'THIRD-PARTY-NOTICES.md'],
  ]) {
    test(`R3: the mark ${name} stops it before vpk`, windows, (t) => {
      const run = pack(t, { [place]: MARK });
      refused(run, 'stand-in');
      assert.equal(run.packed, false);
    });
  }

  for (const [name, planted, said] of [
    ['another than the program carries', { 'published/WayPoint.CloseHelper.exe': 'changed' }, 'another WayPoint.CloseHelper.exe'],
    ['that carries no digest', { 'published/WayPoint.App.dll': 'x' }, 'another WayPoint.CloseHelper.exe'],
  ]) {
    test(`a helper ${name} is not packed`, windows, (t) => {
      const run = pack(t, planted);
      refused(run, said);
      assert.equal(run.packed, false);
    });
  }

  test('R3: nothing is copied in between the check and vpk', () => {
    const script = read('tools/release/pack.ps1');
    const at = script.indexOf("\n& (Join-Path $PSScriptRoot 'check-stand-in.ps1') -Folder $publish\n");
    const vpk = script.indexOf('\n& vpk @pack\n');
    assert.ok(at > 0 && vpk > at);
    assert.doesNotMatch(script.slice(at, vpk), /Copy-Item|Move-Item|New-Item|Set-Content|Out-File|dotnet/);
  });
});

test('R1: the mark is built into the library', () => {
  const outside = read(PROJECT).split('<!--').map((part, i) => (i ? part.slice(part.indexOf('-->') + 3) : part)).join('');
  assert.match(outside, /<ItemGroup>\s*<AssemblyMetadata Include="[^"]+" Value="\$\(StandInMark\)" \/>\s*<\/ItemGroup>/);
});

test('R4: the command line alone turns the stand-in on, and the build says so', windows, () => {
  const ask = (set, ...args) => {
    const env = Object.fromEntries(Object.entries(process.env).filter(([name]) => name.toLowerCase() !== 'simconnectstandin'));
    const run = spawnSync('dotnet', ['msbuild', join(ROOT, 'src/WayPoint.App/WayPoint.App.csproj'), '-t:CheckStandIn', '-nologo', '-nodeReuse:false', ...args],
      { encoding: 'utf8', env: { ...env, ...set } });
    return { status: run.status, said: `${run.stdout}${run.stderr}` };
  };
  const plain = ask({});
  assert.equal(plain.status, 0, plain.said);
  assert.doesNotMatch(plain.said, /stand-in/);
  const asked = ask({}, '-p:SimConnectStandIn=true');
  assert.equal(asked.status, 0, asked.said);
  assert.match(asked.said, /This build holds the stand-in for SimConnect/);
  const found = ask({ SimConnectStandIn: 'true' });
  assert.notEqual(found.status, 0, found.said);
  assert.match(found.said, /error : The environment variable SimConnectStandIn is set/);
});

test('R4: only the switch brings the stand-in into the program, and nothing sets the switch', () => {
  const app = read('src/WayPoint.App/WayPoint.App.csproj');
  const naming = app.split('\n').filter((line) => line.includes('SimStandIn'));
  assert.equal(naming.length, 1);
  assert.match(naming[0], /<ProjectReference [^>]*Condition="'\$\(SimConnectStandIn\)' == 'true'" \/>/);
  // Without the switch the SDK is needed, as its two errors say.
  for (const needed of ['<Reference Include="Microsoft.FlightSimulator.SimConnect"', '<None Include="$(SimConnectNative)"', '<Target Name="CheckSimConnect"']) {
    assert.match(app.split('\n').find((line) => line.includes(needed)), /Condition="'\$\(SimConnectStandIn\)' != 'true'"/);
  }
  const builds = ['src', 'tests'].flatMap((top) => readdirSync(join(ROOT, top), { withFileTypes: true }).filter((d) => d.isDirectory())
    .flatMap((d) => readdirSync(join(ROOT, top, d.name)).filter((f) => /\.(csproj|props|targets)$/.test(f)).map((f) => `${top}/${d.name}/${f}`)));
  assert.ok(builds.includes(PROJECT));
  for (const file of ['Directory.Build.props', 'tools/release/pack.ps1', ...builds]) {
    assert.doesNotMatch(read(file), /<SimConnectStandIn\b|SimConnectStandIn=/, file);
    if (file !== 'src/WayPoint.App/WayPoint.App.csproj') assert.doesNotMatch(read(file), /Include="[^"]*SimStandIn/, file);
  }
});
