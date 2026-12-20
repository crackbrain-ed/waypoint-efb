// The link and the text of a report. The link is only read here, never opened.
import assert from 'node:assert/strict';
import { readFileSync } from 'node:fs';
import { test } from 'node:test';
import { isReportLink, MAX_LINK, reportLink, reportText, type ReportFact, type ReportKind, type ReportTyped } from './report.ts';

const start = 'https://github.com/crackbrain-ed/waypoint-efb/issues/new?template=';
const facts: ReportFact[] = [{ id: 'version', name: 'wayPoint', text: '1.0.8 (installer)' }, { id: 'log1', name: 'Log', text: "10:01:40 Can't read it\nat WayPoint.App…" }];
const typed = (title = 'A title', what = 'It stopped', did = ''): ReportTyped => ({ title, what, did });
const read = (href: string) => Object.fromEntries(new URL(href).searchParams);

test('what fits is all in the link, and each value comes back as it was typed', () => {
  const { href, copies } = reportLink('problem', typed("Can't (book) *it*!", 'Line one\r\nline two & more = 100% #1 + ?', 'Я нажал кнопку 🛫'), facts);
  assert.equal(copies, false);
  assert.ok(href.startsWith(`${start}problem.yml&title=`));
  assert.deepEqual(read(href), {
    template: 'problem.yml', title: "Can't (book) *it*!", what: 'Line one\nline two & more = 100% #1 + ?', did: 'Я нажал кнопку 🛫',
    details: "wayPoint: 1.0.8 (installer)\nLog: 10:01:40 Can't read it\nat WayPoint.App…",
  });
  assert.doesNotMatch(href, /[!'()* ]/);
  assert.match(href, /%27t%20%28book%29%20%2Ait%2A%21/);
});

test('an idea has its own fields', () => {
  const { href } = reportLink('idea', typed('An idea', 'More of it', 'never sent'), [facts[0]]);
  assert.deepEqual(read(href), { template: 'idea.yml', title: 'An idea', wanted: 'More of it', details: 'wayPoint: 1.0.8 (installer)' });
});

test('too long: first the details are to be pasted, then what you did is cut, then what happened', () => {
  const long: ReportFact[] = [{ id: 'log1', name: 'Log', text: 'failed '.repeat(300) }];
  const paste = 'Paste the copied details here.';
  const one = reportLink('problem', typed('T', 'what', 'did'), long);
  assert.deepEqual([one.copies, read(one.href)], [true, { template: 'problem.yml', title: 'T', what: 'what', did: 'did', details: paste }]);
  const two = reportLink('problem', typed('T', 'w'.repeat(1000), '🛫'.repeat(300)), long);
  const cut = read(two.href);
  assert.deepEqual([two.copies, cut.what, cut.details], [true, 'w'.repeat(1000), paste]);
  assert.match(cut.did, /^(🛫)+…$/u);
  const three = reportLink('problem', typed('T', 'я'.repeat(1000), 'did it'), long);
  assert.deepEqual([read(three.href).did, read(three.href).title], ['…', 'T']);
  assert.match(read(three.href).what, /^я+…$/);
  // As much as there is room for.
  for (const { href } of [two, three]) assert.ok(href.length <= MAX_LINK && href.length > MAX_LINK - 24, `${href.length}`);
});

/** Sec17: what is typed is only ever a value. */
test('no value changes where the link goes, adds a field or makes it longer than it may be', () => {
  const pieces = ['#', '&template=x', '&labels=bug&body=y', '?', '://other.example/', '@other.example', '\n', '\r\n', '%0A', '%', '+', '=', '\\', '..', '/../../', '"', '<b>', ';',
    'Привет ', 'ü', '漢字', '🛫', '👩‍✈️', '\ud83d', '\udeeb', ' ', 'a word ', "it's", '\u0000', '\u202e'];
  // The same numbers on every run.
  let seed = 1;
  const next = (n: number) => { seed = (seed * 48271) % 2147483647; return seed % n; };
  const text = (max: number) => Array.from({ length: next(max) }, () => pieces[next(pieces.length)]).join('');
  const seen = { whole: 0, cut: 0 };
  const inputs: [ReportKind, ReportTyped, ReportFact[]][] = Array.from({ length: 600 }, (_, i) => [i % 3 ? 'problem' : 'idea',
    typed(`t${text(20)}`, `w${text(i % 2 ? 300 : 20)}`, text(i % 5 ? 100 : 10)), i % 4 ? [{ id: 'log1', name: 'Log', text: text(i % 7 ? 10 : 400) }] : []]);
  for (const piece of [...pieces, 'x'.repeat(10_000), '🛫'.repeat(10_000), '%'.repeat(10_000)]) inputs.push(['problem', typed(piece, piece, piece), [{ id: 'a', name: piece, text: piece }]]);
  for (const [kind, t, f] of inputs) {
    const { href, copies } = reportLink(kind, t, f);
    assert.ok(href.length <= MAX_LINK, `${href.length}`);
    assert.ok(href.startsWith(`${start}${kind}.yml`) && isReportLink(href, kind), href);
    const url = new URL(href);
    assert.deepEqual([url.origin, url.pathname, url.hash, url.username], ['https://github.com', '/crackbrain-ed/waypoint-efb/issues/new', '', '']);
    const names = [...url.searchParams.keys()];
    assert.deepEqual(names, (kind === 'idea' ? ['template', 'title', 'wanted', 'details'] : ['template', 'title', 'what', 'did', 'details']).filter((n) => names.includes(n)));
    const clean = (s: string) => s.trim().replace(/\r\n?/g, '\n').replace(/\p{Cs}/gu, '');
    if (copies) seen.cut++;
    else {
      seen.whole++;
      assert.equal(url.searchParams.get('title') ?? '', clean(t.title));
      assert.equal(url.searchParams.get(kind === 'idea' ? 'wanted' : 'what') ?? '', clean(t.what));
    }
    for (const value of url.searchParams.values()) assert.doesNotMatch(value, /\p{Cs}|\ufffd/u);
  }
  assert.ok(seen.whole > 100 && seen.cut > 100, JSON.stringify(seen));
});

test('the links the program is tested with are the ones the page makes', () => {
  const links = JSON.parse(readFileSync(new URL('../../../tests/fixtures/report/links.json', import.meta.url), 'utf8'));
  for (const { kind, typed: t, facts: f, href } of links) assert.equal(reportLink(kind, t, f).href, href);
  assert.ok(links.some((l: { href: string }) => l.href.length > MAX_LINK - 12));
});

test('a link that is not the form is told from one that is', () => {
  for (const [href, ours] of [[`${start}problem.yml&title=a`, true], [`${start}idea.yml&title=a`, false], [`${start}problem.yml&labels=bug`, false], [`${start}problem.yml#x`, false],
    ['https://github.com.other.example/crackbrain-ed/waypoint-efb/issues/new?template=problem.yml', false], ['http://github.com/crackbrain-ed/waypoint-efb/issues/new?template=problem.yml', false],
    ['https://github.com/other/waypoint-efb/issues/new?template=problem.yml', false]] as const) assert.equal(isReportLink(href, 'problem'), ours, href);
});

test('the text to copy holds all of it, and a fact left out is in neither', () => {
  assert.equal(reportText('problem', typed('A title ', 'It stopped', 'Pressed it'), facts),
    "Title\nA title\n\nWhat happened\nIt stopped\n\nWhat you did before\nPressed it\n\nDetails\nwayPoint: 1.0.8 (installer)\nLog: 10:01:40 Can't read it\nat WayPoint.App…");
  assert.equal(reportText('idea', typed('T', 'More', 'x'), []), 'Title\nT\n\nWhat you would like\nMore');
  assert.doesNotMatch(reportLink('problem', typed(), [facts[0]]).href + reportText('problem', typed(), [facts[0]]), /WayPoint\.App|Log/);
  assert.equal('details' in read(reportLink('problem', typed(), []).href), false);
});

/** The ids are a contract with released versions: the link names them. */
test('the forms on GitHub have the fields the link fills in', () => {
  const form = (name: string) => readFileSync(new URL(`../../../.github/ISSUE_TEMPLATE/${name}`, import.meta.url), 'utf8');
  const ids = (text: string) => [...text.matchAll(/^    id: (\w+)$/gm)].map((m) => m[1]);
  assert.deepEqual(ids(form('problem.yml')), ['what', 'did', 'details']);
  assert.deepEqual(ids(form('idea.yml')), ['wanted', 'details']);
  assert.match(form('problem.yml'), /^labels: \["bug"\]$/m);
  assert.match(form('idea.yml'), /^labels: \["enhancement"\]$/m);
  assert.equal(form('config.yml'), 'blank_issues_enabled: true\n');
});
