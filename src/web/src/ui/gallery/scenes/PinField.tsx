import { useLayoutEffect, useRef } from 'react';
import { PinField, type PinHandle } from '../../form/PinField.tsx';
import { State } from '../State.tsx';

const words = { label: 'PIN', digits: 8, press: 'example', onDone: () => {}, keys: { label: 'Keys for the PIN', clear: 'Clear', back: 'Delete' } };

export const views = ['states', 'focus', 'tablet'];

export default function Scene({ view }: { view?: string }) {
  const place = useRef<HTMLDivElement>(null), handle = useRef<PinHandle>(null);
  // An invented PIN in the one that is typed.
  useLayoutEffect(() => { for (const one of place.current!.querySelectorAll<HTMLInputElement>('[data-typed] input')) one.value = '1234'; }, []);
  return (
    <div className="g-states" ref={place}>
      {view === 'focus' ? <State name="it takes the focus"><PinField {...words} focus ref={handle} /></State>
        : view === 'tablet' ? <><State name="with the tablet's keys"><div data-typed><PinField {...words} tablet /></div></State><State name="with the keys, waiting"><PinField {...words} tablet waiting error="Wait 30 s, then try again." /></State></>
          : (
            <>
              <State name="empty"><PinField {...words} /></State>
              <State name="typed"><div data-typed><PinField {...words} /></div></State>
              <State name="wrong"><PinField {...words} help="4 to 8 digits." error="Wrong PIN." /></State>
              <State name="wait"><PinField {...words} waiting error="Wait 30 s, then try again." /></State>
            </>
          )}
    </div>
  );
}

export function check(view?: string): string[] {
  return view === 'focus' && document.activeElement !== document.querySelector('.wl-pin-field__input') ? ['the field does not have the focus'] : [];
}
