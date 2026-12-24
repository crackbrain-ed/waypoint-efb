// What the page keeps in the browser: four choices of this window, and nothing else.
import assert from 'node:assert/strict';
import { afterEach, beforeEach, test } from 'node:test';
import { file, under } from '../testing/wire.ts';
import { kept, read, subscribe, write, type KeptId } from './keep.ts';

const four = ['wl-theme', 'wl-weather-from', 'wl-weather-to', 'wl-started'];
/** start.js and startPicture.ts write this one before the page is there: keep.ts lists it and has no way to write it. */
const byTheStart = 'started';

class Held {
  map = new Map<string, string>();
  getItem(key: string) { return this.map.get(key) ?? null; }
  setItem(key: string, value: string) { this.map.set(key, String(value)); }
  removeItem(key: string) { this.map.delete(key); }
}
let local: Held, session: Held;
const give = (name: string, get: () => unknown) => Object.defineProperty(globalThis, name, { get, configurable: true });
beforeEach(() => {
  [local, session] = [new Held(), new Held()];
  give('localStorage', () => local);
  give('sessionStorage', () => session);
});
const ids = (Object.keys(kept) as (keyof typeof kept)[]).filter((id) => id !== byTheStart) as KeptId[];
afterEach(() => ids.forEach((id) => write(id, null)));
const anything = write as unknown as (id: string, value: unknown) => void;

test('risk 5: the list has four keys, and only the three choices can be written', () => {
  assert.deepEqual(Object.values(kept).map((k) => k.key), four);
  write('theme', 'light');
  write('weatherFrom', 'metar');
  write('weatherTo', 'brief');
  anything(byTheStart, '1');
  for (const other of ['pin', 'wl-theme', 'constructor', '__proto__']) anything(other, 'x');
  for (const value of ['1234', 'XAMPLE1', '', 4, undefined, { a: 1 }]) anything('theme', value);
  assert.deepEqual([...local.map], [['wl-theme', 'light'], ['wl-weather-from', 'metar'], ['wl-weather-to', 'brief']]);
  assert.deepEqual([...session.map], []);
  assert.deepEqual([read('theme'), read('weatherFrom'), read('weatherTo'), read(byTheStart)], ['light', 'metar', 'brief', null]);
});

test('what is there and is not one of its values is not taken', () => {
  local.map.set('wl-theme', 'purple');
  assert.equal(read('theme'), null);
  local.map.set('wl-theme', 'windows');
  assert.equal(read('theme'), 'windows');
  session.map.set('wl-started', '1');
  assert.equal(read(byTheStart), '1');
});

test('a choice taken back is gone, and who listens is told', () => {
  let told = 0;
  const off = subscribe(() => told++);
  write('theme', 'dark');
  write('theme', null);
  assert.deepEqual([read('theme'), [...local.map], told], [null, [], 2]);
  off();
  write('theme', 'dark');
  assert.equal(told, 2);
});

test('risk 5: with storage that throws, is closed or is missing, a choice holds as long as the page does', () => {
  const throws = () => { throw new Error('closed'); };
  const broken: [string, () => unknown][] = [
    ['each call throws', () => ({ getItem: throws, setItem: throws, removeItem: throws })], ['the property throws', throws], ['there is none', () => undefined], ['it is null', () => null],
  ];
  for (const [how, get] of broken) {
    give('localStorage', get);
    give('sessionStorage', get);
    assert.equal(read('theme'), null, how);
    assert.equal(read(byTheStart), null, how);
    write('theme', 'light');
    assert.equal(read('theme'), 'light', how);
    write('theme', null);
    assert.equal(read('theme'), null, how);
  }
});

test('no other file of the page speaks to the browser\'s storage', () => {
  const words = /localStorage|sessionStorage|indexedDB|document\.cookie/;
  const files = under('src/web/src/', /\.tsx?$/).filter((f) => !/\/testing\/|\.test\.ts$/.test(f));
  assert.deepEqual(files.filter((f) => words.test(file(f))), ['src/web/src/wire/keep.ts']);
});
