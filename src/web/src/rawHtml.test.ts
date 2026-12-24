// No text from outside is ever put in as HTML (plan 1.0.15, S3), and nothing the page puts in needs an inline style or script,
// which the tablet's policy refuses.
import assert from 'node:assert/strict';
import { readdirSync, readFileSync } from 'node:fs';
import { test } from 'node:test';
import { JSDOM } from 'jsdom';

const root = new URL('../../../', import.meta.url);
const read = (path: string) => readFileSync(new URL(path, root), 'utf8');
const RAW = /dangerouslySetInnerHTML|innerHTML|outerHTML|insertAdjacentHTML|createContextualFragment|DOMParser|document\.write|srcdoc|setHTML|\beval\(|new Function|setAttribute\(\s*['"]style/i;

// The page's own source, the tablet's two scripts, and the scripts of the design system the page loads. Line's sprite is
// held from now on, before a page loads it.
const files = [...new Set([
  ...(readdirSync(new URL('src/web/src/', root), { recursive: true }) as string[]).map((f) => `src/web/src/${f.replaceAll('\\', '/')}`)
    .filter((f) => /\.tsx?$/.test(f) && !/\.test\.tsx?$|\/testing\//.test(f)),
  'src/web/tablet/filler.js', 'src/web/tablet/helper.js',
  ...[...read('src/web/src/main.tsx').matchAll(/'(?:\.\.\/)+(design-system\/[^']+\.js)'/g)].map((m) => m[1]),
  'design-system/line/icons.js',
])];

test('raw HTML is put in at five places only, each fed by drawings that ship with wayPoint', () => {
  assert.ok(files.length > 100);
  const found = files.flatMap((file) => read(file).split(/\r?\n/).filter((line) => RAW.test(line)).map((line) => `${file}: ${line.trim()}`));
  assert.deepEqual(found.sort(), [
    'design-system/icons.js: document.body.insertAdjacentHTML("afterbegin", svg);',
    'design-system/line/icons.js: function put() { if (!document.querySelector("svg[data-wl-icons]")) document.body.insertAdjacentHTML("afterbegin", s); }',
    'design-system/skylines.js: document.body.insertAdjacentHTML("afterbegin", svg);',
    'src/web/src/components/AppIcon.tsx: if (own !== undefined) return <svg className="wp-icon" viewBox="0 0 24 24" aria-hidden="true" data-app={id} dangerouslySetInnerHTML={{ __html: own }} />;',
    "src/web/tablet/helper.js: box.innerHTML = '<i></i><i></i>';",
  ]);
  assert.match(read('src/web/src/components/AppIcon.tsx'), /const own = drawings\.get\(id\);/);
});

test('the drawings put in as HTML have no script and no inline style; the skylines get theirs by script', () => {
  for (const file of readdirSync(new URL('design-system/app-icons/', root))) assert.doesNotMatch(read(`design-system/app-icons/${file}`), /<script|<style|\s(?:style|on\w+)=/i, file);
  for (const name of ['icons', 'skylines', 'line/icons']) {
    const { window } = new JSDOM('<!doctype html><body><div id="root"></div></body>', { runScripts: 'outside-only' });
    const put = window.Element.prototype.insertAdjacentHTML;
    let markup = '';
    window.Element.prototype.insertAdjacentHTML = function (where, html) { markup += html; put.call(this, where, html); };
    window.eval(read(`design-system/${name}.js`));
    assert.match(markup, /<symbol/, name);
    assert.doesNotMatch(markup, /<script|<style|\s(?:style|on\w+)=/i, name);
    const box = window.document.body.firstElementChild as SVGElement;
    if (name === 'line/icons') assert.equal(box.getAttribute('display'), 'none', name);
    else assert.equal(box.style.position, 'absolute', name);
    if (name === 'skylines') for (const drawn of box.querySelectorAll('path, circle')) assert.match(drawn.getAttribute('style')!, /^fill: ?(?:none|var\(--color-skyline-[a-z]+\))/);
    assert.equal(box.querySelectorAll('[data-look]').length, 0, name);
  }
});
