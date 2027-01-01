// Accounts on the Settings page: what is saved, what comes back, and what a device may do. The page is whole; the core is the test's.
import assert from 'node:assert/strict';
import { after, test } from 'node:test';
import { SITE } from '../../oldNames.ts';
import type { Plugin, PluginCatalogue, PluginSetting, SessionState } from '../../state.ts';
import { openMore, refusedKey } from '../../testing/aroundViews.ts';
import { act, close, document, window } from '../../testing/dom.ts';
import { catalogueFor } from '../../testing/plugins.ts';
import { until } from '../../testing/line.ts';
import { allOpen, core, onlyOnPc, openSettings, tick } from '../../testing/settings.ts';
import { load, loadSetup } from '../../testing/snapshots.ts';

// A test that fails leaves its page open, and with it the clock of the page.
after(() => { window.close(); return close(); });
const KEY = 'not-a-real-key-4711', TAG = '<img src=x onerror=alert(1)>', usage = '/api/setup/fr24/usage';
const full = (more = {}) => ({ ...loadSetup('vamsys-done'), ...more }) as ReturnType<typeof loadSetup>;
const withKey = { realWorld: { hasKey: true, last4: '9876', ceiling: 2000, left: 1500, last30Days: 500 } };
const signed = (sessions: Record<string, SessionState>) => ({ ...load('start-empty'), sessions });
const plugin = (more: Partial<Plugin> & { id: string }): Plugin => ({ name: more.id, group: 'networks', icon: 'globe', benefit: 'What it gives.', state: 'on', reason: null, ...more }) as Plugin;
const of = (...plugins: Plugin[]): PluginCatalogue => ({ plugins });
const refuse = (message: string, code = 'refused') => ({ error: { code, message } });
const dialog = () => document.querySelector<HTMLElement>('.wl-dialog');
const answerIn = (words: string) => [...dialog()!.querySelectorAll('button')].find((b) => b.textContent === words)!;
const input = (row: HTMLElement) => row.querySelector('input')!;

test('F7.2: one row for each service, with what is saved, its sign-in and one press; there is no sign-out', async () => {
  const snapshot = signed({ vamsys: 'signedIn', simbrief: 'signedOut', vatsim: 'signedIn' }), holds = core(full(withKey), undefined, snapshot);
  const { page, row, end } = await openSettings({ snapshot, holds });
  const said = page.all('[data-v="acct.rows"] .wl-row').map((r) => [r.querySelector('.wl-row__name')!.textContent, r.querySelector('.wl-row__note')!.textContent, r.querySelector('button')!.textContent]);
  assert.deepEqual(said, [['vAMSYS', 'airline.example, signed in', 'Change'], ['SimBrief', 'example-pilot, not signed in', 'Change'], ['VATSIM', '9000001, signed in', 'Change'], ['Flightradar24', 'Key ends in 9876', 'Change']]);
  assert.equal(row('account-vamsys').querySelector('button')!.getAttribute('aria-label'), 'Change: vAMSYS account');
  await allOpen(page);
  assert.doesNotMatch(page.text(), /sign out/i);
  end();
});

test('a press opens the fields under the row, one press closes them; opening sends nothing but the question of what was used, each time', async () => {
  const { press, sent, row, holds, end } = await openSettings({ holds: core(full(withKey)) });
  for (const id of ['vamsys', 'simbrief', 'vatsim']) {
    await press(`account-${id}`, 'acct.open');
    assert.ok(row(`account-${id}`).querySelector('.wl-row__under'), id);
    await press(`account-${id}`, 'acct.open');
    assert.equal(row(`account-${id}`).querySelector('.wl-row__under'), null, id);
  }
  assert.deepEqual(sent, []);
  await press('account-fr24', 'acct.open');
  assert.deepEqual(sent.map((s) => [s.url, s.body]), [[usage, { version: holds.view.version }]]);
  await sent.pop()!.answer(holds.view);
  await press('account-fr24', 'acct.open');
  await press('account-fr24', 'acct.open');
  assert.deepEqual(sent.map((s) => s.url), [usage]);
  end();
});

test('risk 1: a typed key is gone with the press, saved or refused, and is never on the page again', async () => {
  const { page, press, sent, type, row, holds, end } = await openSettings({ holds: core(full()) }), at = 'account-fr24-key';
  await press('account-fr24', 'acct.open');
  assert.equal(input(row(at)).type, 'password');
  for (const answer of ['refused', 'saved']) {
    type(at, KEY);
    await press(at, 'acct.key.save');
    assert.equal(input(row(at)).value, '', answer);
    const post = sent.pop()!;
    assert.deepEqual([post.url, post.body], ['/api/setup/fr24', { version: holds.view.version, token: KEY }]);
    if (answer === 'saved') Object.assign(holds, core(full(withKey)));
    await (answer === 'refused' ? post.answer(refuse('The key was not accepted.'), 409) : post.answer(holds.view));
    await tick();
    if (answer === 'refused') assert.match(row(at).textContent!, /The key was not accepted\./);
    assert.ok(!document.documentElement.outerHTML.includes(KEY), answer);
  }
  assert.match(row('account-fr24-key-saved').textContent!, /^Saved, ends in 9876Remove$/);
  assert.match(row('account-fr24').textContent!, /Key ends in 9876/);
  end();
});

test('risk 1: closing the row forgets what was typed, and a key a core sends whole is not written out', async () => {
  const { press, type, row, end } = await openSettings({ holds: core(full()) });
  await press('account-fr24', 'acct.open');
  type('account-fr24-key', KEY);
  await press('account-fr24', 'acct.open');
  await press('account-fr24', 'acct.open');
  assert.equal(input(row('account-fr24-key')).value, '');
  end();
  const holds = core(full(withKey));
  holds.catalogue.plugins.find((p) => p.id === 'fr24')!.settings![0].value = KEY;
  const odd = await openSettings({ holds });
  await allOpen(odd.page);
  assert.ok(!document.documentElement.outerHTML.includes(KEY));
  odd.end();
});

test('risk 7: Remove asks first; only the answer Remove sends, and Keep it, Escape and a refusal leave the key', async () => {
  const { page, press, sent, holds, row, end } = await openSettings({ holds: core(full(withKey)) }), at = 'account-fr24-key-saved';
  await press('account-fr24', 'acct.open');
  await sent.pop()!.answer(holds.view);
  await tick();
  await press(at, 'acct.key.remove');
  assert.equal(dialog()!.querySelector('h2')!.textContent, 'Remove the saved key of Flightradar24?');
  page.click(answerIn('Keep it'));
  assert.equal(dialog(), null);
  await press(at, 'acct.key.remove');
  page.key('Escape');
  assert.deepEqual([dialog(), sent], [null, []]);
  await press(at, 'acct.key.remove');
  page.click(answerIn('Remove'));
  await tick();
  assert.deepEqual(sent.map((s) => [s.url, s.body]), [['/api/setup/fr24/remove', { version: holds.view.version }]]);
  await sent.pop()!.answer(refuse('It could not be removed.'), 500);
  await tick();
  assert.match(row(at).textContent!, /Saved, ends in 9876.*It could not be removed\./);
  end();
});

test('F7.12: a key whose plugin is out has one row and one Remove, which asks too; on a device it says where', async () => {
  const kept = (canChange: boolean): PluginCatalogue => { const c = catalogueFor(full()); c.page!.kept = [{ id: 'gone', name: 'Example Gone', label: 'Key', remove: { route: '/api/plugins/gone/settings', with: { key: 'key' } }, canChange }]; return c; };
  const pc = await openSettings({ holds: core(full(), kept(true)) });
  assert.match(pc.text('kept-gone'), /^Example Gone: KeySaved, but its plugin is not working\. Look in Settings, Plugins\.Remove$/);
  await pc.press('kept-gone', 'acct.key.remove');
  pc.page.click(answerIn('Remove'));
  await tick();
  assert.deepEqual(pc.sent.map((s) => [s.url, s.body]), [['/api/plugins/gone/settings', { key: 'key', version: pc.holds.view.version }]]);
  pc.end();
  const phone = await openSettings({ holds: core(full(), kept(false)), lock: { here: 'device' } });
  assert.ok(onlyOnPc(phone.row('kept-gone')));
  // An account that is shut has another such row: the line stands over all of them, and stays there when that account opens.
  const over = () => { const [first, ...rest] = phone.page.all('.wl-sections__one:not([hidden]) .wl-row-group > ul > li').map((li) => li.textContent!); return [first, rest.filter((t) => /on the PC/.test(t)).length]; };
  phone.section('Accounts');
  assert.deepEqual(over(), ['Changed on the PC only.', 0]);
  await phone.press('account-fr24', 'acct.open');
  assert.deepEqual(over(), ['Changed on the PC only.', 0]);
  assert.equal(phone.page.all('.wl-sections__one:not([hidden]) .wl-setting-rows__sign').length, 3, 'the line, the key and the kept key');
  assert.equal(phone.row('kept-gone').querySelectorAll('button').length, 0);
  phone.end();
});

test('risk 9: what is saved goes where the catalogue says, with its field and the values it names, and nothing more', async () => {
  const { press, sent, type, holds, end } = await openSettings({ holds: core(full()) }), version = holds.view.version;
  const change = async (row: string, value: string, id = 'acct.save') => { type(row, value); await press(row, id); const { url, body, answer } = sent.pop()!; await answer(holds.view); await tick(); return [url, body]; };
  for (const id of ['vamsys', 'simbrief', 'vatsim', 'fr24']) await press(`account-${id}`, 'acct.open');
  assert.deepEqual(await change('account-vamsys-site', 'https://other.example'), ['/api/setup/airline', { version, value: 'https://other.example' }]);
  assert.deepEqual(await change('account-simbrief-identity', ' other-pilot '), ['/api/setup/simbrief', { version, from: 'connections', value: 'other-pilot' }]);
  assert.deepEqual(await change('account-vatsim-id', '9000002'), ['/api/setup/vatsim', { version, value: '9000002' }]);
  assert.deepEqual(await change('account-fr24-ceiling', '3000', 'acct.key.limit'), ['/api/setup/fr24-ceiling', { version, ceiling: 3000 }]);
  await press('account-simbrief-browser', 'acct.browser');
  assert.deepEqual([sent[0].url, sent[0].body], ['/api/setup/simbrief/browser', { version, on: true }]);
  end();
  // Routes of another name are followed; one that is no route of a setting is not drawn as a press.
  const setting = (route: string): PluginSetting => ({ key: 'who', kind: 'account', label: 'Who', value: 'a', canChange: true, save: { route, field: 'person', with: { place: 'x' } } });
  const other = await openSettings({ holds: core(full(), of(plugin({ id: 'new', settings: [setting('/api/plugins/new/settings')] }), plugin({ id: 'odd', settings: [setting('https://elsewhere.example/api/setup/x')] }), plugin({ id: 'up', settings: [setting('/api/setup/../reset')] }))) });
  for (const id of ['new', 'odd', 'up']) await other.press(`account-${id}`, 'acct.open');
  other.type('account-new-who', 'b');
  await other.press('account-new-who', 'acct.save');
  assert.deepEqual([other.sent[0].url, other.sent[0].body], ['/api/plugins/new/settings', { version, place: 'x', person: 'b' }]);
  for (const id of ['odd', 'up']) assert.equal(other.row(`account-${id}-who`).querySelectorAll('input, button').length, 0, id);
  other.end();
});

test('two changes one after the other: the second waits and goes out with the version the first one left', async () => {
  const { press, sent, type, holds, end } = await openSettings({ holds: core(full()) });
  await press('account-simbrief', 'acct.open');
  await press('account-vatsim', 'acct.open');
  type('account-simbrief-identity', 'other-pilot');
  await press('account-simbrief-identity', 'acct.save');
  type('account-vatsim-id', '9000002');
  await press('account-vatsim-id', 'acct.save');
  assert.equal(sent.length, 1);
  holds.view = { ...holds.view, version: 'later' };
  await sent.shift()!.answer(holds.view);
  await tick();
  await tick();
  assert.deepEqual(sent.map((s) => s.body), [{ version: 'later', value: '9000002' }]);
  end();
});

test('F7.3: another ID over imported history asks, on a phone too; the answer goes with the same ID, and leaving it changes nothing', async () => {
  for (const here of ['pc', 'device'] as const) {
    const { page, press, sent, type, row, holds, end } = await openSettings({ holds: core(full(), undefined, undefined, here === 'device'), lock: { here } }), at = `account-${SITE.network}-id`, version = holds.view.version;
    await press(`account-${SITE.network}`, 'acct.open');
    const ask = async () => {
      type(at, '9000002');
      await press(at, 'acct.save');
      await sent.pop()!.answer(refuse('Choose what happens to it.', 'history-question'), 409);
      await tick();
      assert.equal(dialog()!.querySelector('h2')!.textContent, 'You have imported VATSIM history');
    };
    await ask();
    page.click(answerIn("Don't change the ID"));
    await tick();
    assert.deepEqual([dialog(), sent.length, input(row(at)).value], [null, 0, '9000002'], here);
    assert.doesNotMatch(row(at).textContent!, /Choose what happens/);
    for (const [words, history] of [['Keep it', 'keep'], ['Remove the imported history', 'remove']]) {
      await ask();
      page.click(answerIn(words));
      await tick();
      const post = sent.pop()!;
      assert.deepEqual([post.url, post.body], ['/api/setup/vatsim', { version, value: '9000002', history }], here);
      await post.answer(holds.view);
      await tick();
    }
    end();
  }
});

test('a value that is not right is held back with its reason: digits, and a number inside its range', async () => {
  const setting: PluginSetting = { key: 'n', kind: 'number', label: 'How many', value: 3, min: 1, max: 9, save: { route: '/api/setup/example', field: 'n' }, canChange: true };
  const holds = core(full());
  holds.catalogue.plugins.push(plugin({ id: 'few', settings: [{ key: 'who', kind: 'account', label: 'Who', value: 'a' }, setting] }));
  const { press, sent, type, row, end } = await openSettings({ holds });
  for (const id of ['few', 'vatsim']) await press(`account-${id}`, 'acct.open');
  const wrong = async (at: string, value: string, id = 'acct.save') => { type(at, value); await press(at, id); return row(at).querySelector('.wl-text-field__error')!.textContent; };
  for (const bad of ['0', '10', '2.5', 'x']) assert.equal(await wrong('account-few-n', bad, 'acct.key.limit'), 'Choose a whole number from 1 to 9.', bad);
  assert.equal(await wrong('account-vatsim-id', 'abc'), 'Digits only: the number you sign in to VATSIM with.');
  assert.equal(await wrong('account-vatsim-id', ''), 'Nothing is typed.');
  assert.deepEqual(sent, []);
  end();
});

test('until its account is there a row holds only the field for it', async () => {
  const { press, text, row, end } = await openSettings({ holds: core(full({ identifier: null, simbrief: 'none', proof: null })) });
  assert.match(text('account-simbrief'), /^SimBriefNot set up\. .*Add$/);
  await press('account-simbrief', 'acct.open');
  assert.deepEqual([...row('account-simbrief').querySelectorAll('.wl-row__name')].map((n) => n.textContent), ['SimBrief', 'SimBrief Pilot ID or username']);
  assert.equal(row('account-simbrief').querySelectorAll('[role="switch"]').length, 0);
  end();
});

test('the sign-in follows the live session, is a press where the site has one, and a plugin that failed can\'t tell', async () => {
  const snapshot = signed({ vatsim: 'signedOut' }), opened = await openSettings({ snapshot, holds: core(full(), undefined, snapshot) }), { page, press, sent, row, holds, end } = opened, at = 'account-vatsim-signIn';
  await press('account-vatsim', 'acct.open');
  assert.match(row(at).textContent!, /Not signed in/);
  await press(at, 'acct.sign');
  assert.deepEqual(sent.map((s) => s.url), ['/api/sessions/vatsim/sign-in']);
  const reads = holds.reads.length;
  page.update(signed({ vatsim: 'signedIn' }));
  await tick();
  assert.match(row(at).textContent!, /Signed in$/);
  assert.match(row('account-vatsim').textContent!, /9000001, signed in/);
  assert.deepEqual(holds.reads.slice(reads), ['plugins'], 'the plugins are read again after a sign-in');
  end();
  const failed = core(full(), undefined, snapshot);
  failed.catalogue.plugins.find((p) => p.id === 'vatsim')!.state = 'failed';
  const broken = await openSettings({ snapshot, holds: failed });
  await broken.press('account-vatsim', 'acct.open');
  assert.match(broken.text(at), /Not known while the plugin is not working\./);
  assert.equal(broken.row(at).querySelectorAll('button').length, 0);
  broken.end();
});

test('a planner that failed shows the help in the place of the plan it told of before', async () => {
  const holds = core(full({ proof: loadSetup('vamsys-done').proof })), at = 'account-simbrief-identity';
  const good = await openSettings({ holds });
  await good.press('account-simbrief', 'acct.open');
  const before = good.row(at).querySelector('.wl-row__note')!.textContent!;
  good.end();
  holds.catalogue.plugins.find((p) => p.id === 'simbrief')!.state = 'failed';
  const broken = await openSettings({ holds });
  await broken.press('account-simbrief', 'acct.open');
  assert.match(before, /Latest plan there/);
  assert.doesNotMatch(broken.text(at), /Latest plan there/);
  broken.end();
});

test('risk 10: on a device a key is neither added nor removed and says where; the limit, Check again, Sign in and the browser are drawn and sent', async () => {
  const snapshot = signed({ vatsim: 'signedOut' }), holds = core(full(withKey), undefined, snapshot, true);
  const { page, press, sent, type, row, end } = await openSettings({ snapshot, holds, lock: { here: 'device' } });
  await allOpen(page);
  for (const s of sent.splice(0)) await s.answer(holds.view);
  await tick();
  assert.deepEqual(page.all('[data-press="acct.key.save"], [data-press="acct.key.remove"], input[type="password"]'), []);
  assert.match(row('account-fr24-key').textContent!, /Saved, ends in 9876/);
  assert.ok(onlyOnPc(row('account-fr24-key')));
  const went = async () => { const { url, answer } = sent.pop()!; await answer(holds.view); await tick(); return url; };
  type('account-fr24-ceiling', '3000');
  await press('account-fr24-ceiling', 'acct.key.limit');
  assert.equal(await went(), '/api/setup/fr24-ceiling');
  await press('account-fr24-usage', 'acct.key.usage');
  assert.equal(await went(), usage);
  await press('account-simbrief-browser', 'acct.browser');
  assert.equal(await went(), '/api/setup/simbrief/browser');
  await press('account-vatsim-signIn', 'acct.sign');
  assert.equal(sent.pop()!.url, '/api/sessions/vatsim/sign-in');
  end();
});

test('the pilot\'s airlines stand under the site; another one is sent by its id and name', async () => {
  const snapshot = load('start-empty');
  snapshot.lists = { version: 'v1', at: 'read', airline: { name: 'Example Air', list: [{ id: '1', name: 'Example Air', prefix: 'XEA', current: true }, { id: '2', name: 'Example Wings', prefix: 'XWN', current: false }] } } as typeof snapshot.lists;
  const { page, press, sent, row, text, end } = await openSettings({ snapshot, holds: core(full()) });
  assert.match(text('account-vamsys'), /Example Air/);
  await press('account-vamsys', 'acct.open');
  assert.match(text('account-vamsys-airline'), /Switching changes the airline in every vAMSYS window you have open\./);
  page.click(row('account-vamsys-airline').querySelector('button')!);
  await tick();
  page.click([...document.querySelectorAll<HTMLElement>('[role="option"]')].find((o) => /Example Wings/.test(o.textContent!))!);
  await tick();
  assert.equal(sent.length, 1);
  assert.deepEqual(sent[0].body, { id: '2', name: 'Example Wings' });
  end();
});

test('risk 2: names, labels, help, values and refusals are text', async () => {
  const setting: PluginSetting = { key: 'who', kind: 'account', label: `Who ${TAG}`, value: `me ${TAG}`, help: `Help ${TAG}`, canChange: true, save: { route: '/api/setup/example', field: 'value' } };
  const { page, press, sent, type, end } = await openSettings({ holds: core(full(), of(plugin({ id: 'x', name: `Name ${TAG}`, benefit: TAG, settings: [setting] }))) });
  await press('account-x', 'acct.open');
  type('account-x-who', 'other');
  await press('account-x-who', 'acct.save');
  await act(async () => { await sent[0].answer(refuse(`No ${TAG}`), 409); });
  await tick();
  for (const words of ['Name', 'Who', 'Help', 'me', 'No']) assert.ok(page.text().includes(`${words} ${TAG}`), words);
  assert.equal(page.all('.wl-page-settings img:not(.wl-picture-choice__image)').length, 0);
  end();
});

test('a help link is drawn only over https to a host its plugin declares', async () => {
  for (const [link, drawn] of [['https://plans.example/account', 1], ['http://plans.example/account', 0], ['https://elsewhere.example/', 0], ['javascript:alert(1)', 0]] as const) {
    const holds = core(full());
    Object.assign(holds.catalogue.page!.about.find((a) => a.id === 'simbrief')!.help!, { link, words: 'Account page', hosts: ['plans.example'] });
    const { page, press, end } = await openSettings({ holds });
    await press('account-simbrief', 'acct.open');
    page.click(page.find('[data-press="acct.where"]'));
    const links = page.all('a[data-press="acct.find"]');
    assert.deepEqual([links.length, links[0]?.getAttribute('href') ?? link, links[0]?.getAttribute('rel') ?? 'noreferrer'], [drawn, link, 'noreferrer']);
    end();
  }
});

test('"Paste a new key" opens the account with the focus in the field for it; a device, where no key is entered, says where to do it', async () => {
  const snapshot = refusedKey();
  for (const here of ['pc', 'device'] as const) {
    const { page, row, end } = await openSettings({ snapshot, holds: core(full(withKey), undefined, snapshot, here === 'device'), lock: { here } });
    page.click(page.button('Fly'));
    await tick();
    openMore(page);
    if (here === 'device') {
      assert.equal(document.querySelectorAll('[data-press="more.key"]').length, 0);
      assert.match(document.body.textContent!, /did not accept your key\. Paste a new key on the PC\./);
      end();
      continue;
    }
    page.click(document.querySelector<HTMLElement>('[data-press="more.key"]')!);
    await until(() => document.activeElement!.closest('.wl-row'));
    assert.equal(document.activeElement === input(row('account-fr24-key')), true, 'the focus is in the field');
    assert.match(row('account-fr24-key').textContent!, /Flightradar24 did not accept the saved key\. A new one is checked with Flightradar24 before it replaces it\. The key stays on this PC\./);
    end();
  }
});
