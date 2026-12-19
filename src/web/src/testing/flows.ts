// The way to what stands on Flows: the accounts and the apps sheet.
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

export async function openApps(page: Page) {
  page.click(link(page, 'Flows'));
  await tick();
  page.click(page.button('Add an app'));
  await tick();
}
