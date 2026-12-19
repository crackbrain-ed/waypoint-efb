// Airports of the directory, for a page under test: the core is not there to answer for them.
import { act, source, window, type Page } from './dom.ts';

const { airportNames } = await source('/src/airports.ts');
export const names: Record<string, string> = { XEXA: 'Exampleton', XEXB: 'Sampleville', XEXC: 'Testford', XEXD: 'Demo Bay', XEXE: 'Mockham' };
for (const [icao, city] of Object.entries(names)) airportNames.put({ icao, iata: `Q${icao.slice(2)}`, name: null, city, country: 'Exampleland' });

export function type(page: Page, selector: string, text: string) {
  const field = page.find<HTMLInputElement>(selector);
  act(() => {
    Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!.call(field, text);
    field.dispatchEvent(new window.Event('input', { bubbles: true }));
  });
}

export const press = (page: Page, selector: string, key: string) =>
  act(() => { page.find(selector).dispatchEvent(new window.KeyboardEvent('keydown', { key, bubbles: true, cancelable: true })); });

/** What the pass's route says, the two fields with what stands in them. */
export function routeOf(page: Page): string {
  const words = (node: Node): string => (node.nodeName === 'INPUT' ? ` ${(node as HTMLInputElement).value} `
    : node.nodeType === 3 ? node.textContent! : [...node.childNodes].map(words).join(''));
  return words(page.find('.fx-pass .fx-route')).replace(/\s+/g, ' ').trim();
}

/** The network switch on the card of one kind of flight. */
export const network = (page: Page, kind: 'vAMSYS' | 'SimBrief', words: 'VATSIM' | 'Offline') =>
  page.click([...page.find(`[aria-label="Network for ${kind}"]`).querySelectorAll('button')].find((b) => b.textContent === words)!);

/** An airport typed into From or To and taken with Enter. */
export function airport(page: Page, selector: '#fly-from' | '#fly-to', text: string) {
  type(page, selector, text);
  press(page, selector, 'Enter');
}
