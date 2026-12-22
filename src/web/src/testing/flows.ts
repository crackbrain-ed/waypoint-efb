// The way to what stands on Flows: the accounts, the lines and the two main switches at its foot.
import { act, type Page } from './dom.ts';

const tick = () => act(async () => {});

export const link = (page: Page, words: string) => page.all('a').find((a) => a.textContent!.trim() === words)!;

/** Flows with the airline flight on VATSIM picked: the one flow that has all three accounts. */
export async function openFlows(page: Page, kind: 'vAMSYS' | 'SimBrief' | 'Free flight' = 'vAMSYS') {
  page.click(link(page, 'Flows'));
  await tick();
  page.click(page.button(kind));
  if (kind !== 'Free flight') page.click(page.button('VATSIM'));
  await tick();
}

export async function openAccount(page: Page, name: 'SimBrief' | 'vAMSYS' | 'VATSIM') {
  await openFlows(page);
  page.click(page.button(`${name} account`));
  await tick();
}

/** The two main switches, at the foot of the flow. */
export const mains = '[aria-label="Starting and closing your apps"]';

/** The line of an app or a program, by its name. */
export const lineOf = (page: Page, name: string) => {
  const found = page.all('.wp-flow-steps > li.wp-flow-step').find((r) => r.querySelector('.wp-flow-step__name')!.textContent === name);
  if (!found) throw new Error(`no line ${name}`);
  return found;
};
