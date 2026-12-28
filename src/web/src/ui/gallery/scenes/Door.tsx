import { Door, Doors } from '../../base/Door.tsx';
import { State } from '../State.tsx';
import { nothing } from '../bookParts.tsx';

const way = (before: string, text: string) => ({ before, text, name: `${text}, show these flights` });
const SENTENCE = 'Missed on 5 of 9 flights since you picked it. Before: on 7 of 11 flights.', WAYS = [way('Missed on ', '5'), way('Missed on 5 of ', '9'), way('Before: on ', '7'), way('Before: on 7 of ', '11')];
export default function Scene() {
  return (
    <div className="g-states">
      <State name="one number"><Door text="142" name="142, show these flights" press="example.open" onPress={nothing} /></State>
      <State name="in a sentence"><p><Doors text={SENTENCE} ways={WAYS} press="example.open" onOpen={nothing} /></p></State>
      <State name="in a title"><h2 style={{ font: 'var(--wl-type-title)' }}><Doors text="14 of 20 times." ways={[way('', '14'), way('14 of ', '20')]} press="example.open" onOpen={nothing} /></h2></State>
    </div>
  );
}

/** The room of a finger is there, and the line of the words is no higher for it. */
export function check(): string[] {
  return [...document.querySelectorAll('.wl-door')].flatMap((e) => {
    const over = getComputedStyle(e, '::after'), size = Math.min(e.getBoundingClientRect().width - 2 * parseFloat(over.left), parseFloat(over.height));
    return [...(size < 43.5 ? [`a number has ${size} px for a finger`] : []), ...(parseFloat(getComputedStyle(e, '::before').borderBottomWidth) >= 0.5 ? [] : ['a number has no line under it'])];
  });
}
