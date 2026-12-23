// The way to what stands on Flows: the accounts, the lines and the two main switches at its foot.
import { act, window, type Page } from './dom.ts';

const tick = () => act(async () => {});

export const link = (page: Page, words: string) => page.all('a').find((a) => a.textContent!.trim() === words)!;

/** Settings, Plugins. */
export async function openPlugins(page: Page) {
  page.click(link(page, 'Settings'));
  await tick();
  page.click(link(page, 'Plugins'));
  await tick();
}

/** A field of an opened row, by its label, and its input. */
export const field = (page: Page, label: string) => {
  const found = page.all('.wp-field').find((f) => f.querySelector('.wp-field__label')!.textContent === label);
  if (!found) throw new Error(`no field ${label}`);
  return found;
};
export const input = (page: Page, label: string) => field(page, label).querySelector('input')!;

export function type(into: HTMLInputElement, value: string) {
  act(() => {
    Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!.call(into, value);
    into.dispatchEvent(new window.Event('input', { bubbles: true }));
  });
}

/** Settings, Plugins, with one row opened by its own press. */
export async function openPlugin(page: Page, name: string) {
  await openPlugins(page);
  const press = rowOf(page, name).querySelector('.wp-flow-step__toggle');
  if (!press) throw new Error(`nothing to open on ${name}`);
  page.click(press);
  await tick();
}

/** A plugin's row, by its name. */
export const rowOf = (page: Page, name: string) => {
  const found = page.all('.wp-conn-group .wp-flow-step').find((r) => r.querySelector('.wp-flow-step__name')!.textContent === name);
  if (!found) throw new Error(`no row ${name}`);
  return found;
};

/** Flows with the airline flight on VATSIM picked: the one flow that has all three accounts. */
export async function openFlows(page: Page, kind: 'vAMSYS' | 'SimBrief' | 'Free flight' = 'vAMSYS', network = 'VATSIM') {
  page.click(link(page, 'Flows'));
  await tick();
  page.click(page.button(kind));
  if (kind !== 'Free flight') page.click(page.button(network));
  await tick();
}

/** The way a pilot takes to an account from Flows: the line's press, and the plugin's row stands open in Settings. */
export async function openAccount(page: Page, name: 'SimBrief' | 'vAMSYS' | 'VATSIM' | 'Flightradar24') {
  await openFlows(page);
  page.click(accountOf(page, name));
  await tick();
  await tick();
}
export const accountOf = (page: Page, name: string) => {
  const found = page.all('button').find((a) => a.getAttribute('aria-label') === `${name} account, in Settings`);
  if (!found) throw new Error(`no account press on ${name}`);
  return found;
};

/** The two main switches, at the foot of the flow. */
export const mains = '[aria-label="Starting and closing your apps"]';

/** The line of an app or a program, by its name. */
export const lineOf = (page: Page, name: string) => {
  const found = page.all('.wp-flow-steps > li.wp-flow-step').find((r) => r.querySelector('.wp-flow-step__name')!.textContent === name);
  if (!found) throw new Error(`no line ${name}`);
  return found;
};
