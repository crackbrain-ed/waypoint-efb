import { Button } from '../../base/Button.tsx';
import { LeadValue } from '../../base/LeadValue.tsx';
import { Sentence } from '../../base/Sentence.tsx';
import { Value } from '../../base/Value.tsx';
import { ValueGrid } from '../../base/ValueGrid.tsx';
import { State } from '../State.tsx';
import { Top } from '../Top.tsx';

const LONG = "The report of the flight before, XAMPLE9 from XEXC to XEXA, was not seen as sent, so the airline may not take a new booking yet.";

export const views = ['states', 'long', 'long-turn'];

export default function Scene({ view }: { view?: string }) {
  if (view === 'long' || view === 'long-turn') {
    const turn = view === 'long-turn';
    return (
      <Top side={<Button icon="external" press="example" onPress={() => {}}>Open the page</Button>}>
        <ValueGrid lead={<LeadValue wire="x.togo" label="To go" figure="104" unit="nm" />}>
          <Value wire="x.level" label="Level" tag={{ text: 'STD' }} figure="FL250" under={{ text: 'plan FL250 here' }} />
          <Value wire="x.ias" label="IAS" figure="280" unit="kt, M .70" />
          <Value wire="x.gs" label="Ground speed" figure="442" unit="kt" />
          <Value wire="x.wind" label="Wind" figure="30" unit="kt" toDeg={0} />
          <Value wire="x.fuel" label="Fuel, plan" figure="5,400" unit="kg" />
          <Value wire="x.eta" label="Landing" figure="about 10:39" unit="Z" />
        </ValueGrid>
        <Sentence tone={turn ? 'turn' : 'caution'} tag={turn ? 'Your turn' : undefined} icon={turn ? 'hand' : 'needs-you'} second="Send it there, or say that it is sent.">{LONG}</Sentence>
      </Top>
    );
  }
  return (
    <div className="g-states">
      <State name="plain"><Sentence icon="coffee">You are away. wayPoint watches the flight and calls you.</Sentence></State>
      <State name="without a sign"><Sentence>Ready.</Sentence></State>
      <State name="at work, and for how long"><Sentence tone="working" icon="power" time="40 s">The first app is starting.</Sentence></State>
      <State name="at work, half of it done"><Sentence tone="working" icon="power" share={0.5} time="1 min 5 s" second="Taking longer than usual.">The first app is starting.</Sentence></State>
      <State name="your turn"><Sentence tone="turn" tag="Your turn" icon="hand">Tick the box on its page.</Sentence></State>
      <State name="caution"><Sentence tone="caution" icon="turbulence">Severe turbulence near XAAAC in about 5 min.</Sentence></State>
      <State name="failed, with what to do"><Sentence tone="failed" app={(window.wlAppIcons ?? [])[0]} second="Start it again, or start it yourself.">The first app didn't start.</Sentence></State>
      <State name="failed, without an app"><Sentence tone="failed" icon="mismatch">The booking was not made.</Sentence></State>
    </div>
  );
}

/** However long the words are, the press stays in the window; at a phone's width the sentence is three or four lines. */
export function check(view?: string): string[] {
  const wrong: string[] = [];
  for (const words of document.querySelectorAll<HTMLElement>('.wl-sentence__words')) if (words.scrollWidth > words.clientWidth + 1) wrong.push(`"${words.textContent}" is cut`);
  if (view === 'states') return wrong;
  const button = document.querySelector('.wl-button')!.getBoundingClientRect(), sentence = document.querySelector('.wl-sentence')!.getBoundingClientRect(), values = document.querySelector('.wl-value-grid')!.getBoundingClientRect();
  if (button.top < 0 || button.bottom > innerHeight || button.right > innerWidth) wrong.push(`the press ends at ${Math.round(button.right)}, ${Math.round(button.bottom)}`);
  if (sentence.top < values.bottom || sentence.bottom > innerHeight / 2) wrong.push(`the sentence stands from ${Math.round(sentence.top)} to ${Math.round(sentence.bottom)}`);
  return wrong;
}
