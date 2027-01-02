// node build.mjs <folder of clang-cl> <WayPoint.CloseHelper.exe> <a.b.c.d>: compiles close-helper.c without any runtime and
// writes the program's SHA-256 beside it. wayPoint carries that digest and starts no other file.
import { spawnSync } from 'node:child_process';
import { createHash } from 'node:crypto';
import { existsSync, mkdirSync, readFileSync, rmSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

const here = (path) => fileURLToPath(new URL(path, import.meta.url));
const [llvm, exe, version] = process.argv.slice(2), work = dirname(exe);
/** Each is one of the libraries Windows itself always takes from System32. */
const IMPORTS = {
  kernel32: 'ExitProcess SetDefaultDllDirectories GetCommandLineW GetCurrentProcess OpenProcess CloseHandle WaitForSingleObject GetProcessTimes QueryFullProcessImageNameW CompareStringOrdinal',
  ntdll: 'NtQueryInformationProcess',
  user32: 'EnumWindows IsWindowVisible IsWindowEnabled GetWindow GetWindowThreadProcessId GetClassNameW GetWindowRect PostMessageW',
};
// Windows' question comes with the start wayPoint asks for, so the program itself asks for no rights. With a manifest inside, one beside it counts for nothing.
const MANIFEST = '<assembly xmlns="urn:schemas-microsoft-com:asm.v1" manifestVersion="1.0"><trustInfo xmlns="urn:schemas-microsoft-com:asm.v3">'
  + '<security><requestedPrivileges><requestedExecutionLevel level="asInvoker" uiAccess="false"/></requestedPrivileges></security></trustInfo></assembly>';
const NAMED = { FileDescription: 'wayPoint: close apps', ProductName: 'wayPoint EFB', FileVersion: version, ProductVersion: version };

const u16 = (...n) => Buffer.from(Uint16Array.from(n).buffer), u32 = (...n) => Buffer.from(Uint32Array.from(n).buffer);
const wide = (text) => Buffer.from(`${text}\0`, 'utf16le');
const even = (b) => Buffer.concat([b, Buffer.alloc(-b.length & 3)]);
/** One entry of a .res file; the first is empty and marks the file. */
const resource = (type, id, data, flags = 0x1030) => even(Buffer.concat([u32(data.length, 32), u16(0xffff, type, 0xffff, id), u32(0), u16(flags, 0x409), u32(0, 0), data]));
/** One block of the version: its length, its value's length, whether that is text, its name, the value and the blocks in it. */
function block(name, value, text, ...inside) {
  const body = Buffer.concat([even(Buffer.concat([u16(0, text ? value.length / 2 : value.length, text ? 1 : 0), wide(name)])), even(value), ...inside.map(even)]);
  body.writeUInt16LE(body.length, 0);
  return body;
}

/** What an import library holds for one call: the call by its name, in that library, for x64. No Windows SDK is needed for it. */
function importOf(call, library) {
  const names = Buffer.from(`${call}\0${library}\0`);
  return Buffer.concat([u16(0, 0xffff, 0, 0x8664), u32(0, names.length), u16(0, 1 << 2), names]);
}

function resources() {
  const ico = readFileSync(here('../WayPoint.App/wayPoint.ico')), count = ico.readUInt16LE(4), [a, b, c, d] = version.split('.').map(Number);
  const icons = Array.from({ length: count }, (_, i) => ico.subarray(6 + 16 * i, 22 + 16 * i));
  const none = Buffer.alloc(0), numbers = [b | (a << 16), d | (c << 16)];
  return Buffer.concat([
    resource(0, 0, none, 0),
    ...icons.map((e, i) => resource(3, i + 1, ico.subarray(e.readUInt32LE(12), e.readUInt32LE(12) + e.readUInt32LE(8)))),
    resource(14, 1, Buffer.concat([ico.subarray(0, 6), ...icons.map((e, i) => Buffer.concat([e.subarray(0, 12), u16(i + 1)]))])),
    resource(16, 1, block('VS_VERSION_INFO', u32(0xfeef04bd, 0x10000, ...numbers, ...numbers, 0x3f, 0, 0x40004, 1, 0, 0, 0), false,
      block('StringFileInfo', none, true, block('040904b0', none, true, ...Object.entries(NAMED).map(([name, value]) => block(name, wide(value), true)))),
      block('VarFileInfo', none, true, block('Translation', u16(0x409, 1200), false)))),
    resource(24, 1, Buffer.from(MANIFEST)),
  ]);
}

function run(tool, args) {
  const done = spawnSync(join(llvm, tool), args, { cwd: work, encoding: 'utf8', windowsHide: true });
  if (done.status !== 0) throw new Error(`${tool}: ${done.error ?? done.stdout + done.stderr}`);
}

mkdirSync(work, { recursive: true });
run('clang-cl.exe', ['/c', '/O1', '/GS-', '/Zl', '/W4', '/WX', '/Foclose-helper.obj', '--', here('close-helper.c')]);
writeFileSync(join(work, 'close-helper.res'), resources());
const imports = Object.entries(IMPORTS).flatMap(([library, calls]) => calls.split(' ').map((call) => [call, `${library}.dll`]));
for (const [call, library] of imports) writeFileSync(join(work, `${call}.import`), importOf(call, library));
rmSync(join(work, 'imports.lib'), { force: true });
run('llvm-ar.exe', ['rcs', 'imports.lib', ...imports.map(([call]) => `${call}.import`)]);
// The simulator's SDK brings LLVM's linker under the name of another of its roles.
const linker = existsSync(join(llvm, 'lld-link.exe')) ? ['lld-link.exe'] : ['wasm-ld.exe', '-flavor', 'link'];
run(linker[0], [...linker.slice(1), '/nodefaultlib', '/entry:entry', '/subsystem:windows', '/Brepro', '/WX', `/out:${exe}`,
  'close-helper.obj', 'close-helper.res', 'imports.lib']);
writeFileSync(`${exe}.sha256`, createHash('sha256').update(readFileSync(exe)).digest('hex'));
