import { Greeting } from '../../base/Greeting.tsx';
import { State } from '../State.tsx';

export default function Scene() {
  return (
    <div className="g-states">
      <State name="without a name"><Greeting>Hi, where do you want to go today?</Greeting></State>
      <State name="with a name"><Greeting>Hi Captain, where do you want to go today?</Greeting></State>
      <State name="with a second line"><Greeting second="Example Air is active now.">Hi, where do you want to go today?</Greeting></State>
      <State name="markup is only text"><Greeting>{'Hi <b>x</b>, where do you want to go today?'}</Greeting></State>
    </div>
  );
}
export const check = () => (document.querySelector('.wl-greeting b') ? ['the name is drawn as markup'] : []);
