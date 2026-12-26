// What a pilot types into a field.
import { act, window } from './dom.ts';

export function type(into: HTMLInputElement, value: string) {
  act(() => {
    Object.getOwnPropertyDescriptor(window.HTMLInputElement.prototype, 'value')!.set!.call(into, value);
    into.dispatchEvent(new window.Event('input', { bubbles: true }));
  });
}
