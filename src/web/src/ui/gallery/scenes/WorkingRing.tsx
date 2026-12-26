import { WorkingRing } from '../../base/WorkingRing.tsx';
import { State } from '../State.tsx';

export default function Scene() {
  return (
    <div className="g-states">
      <State name="at work: it turns"><WorkingRing icon="route-plane" work /></State>
      <State name="beside the sentence and its time">
        <p className="wl-sentence" data-tone="working"><WorkingRing icon="route-plane" work /><span className="wl-sentence__words">The plan is being made.</span><span className="wl-sentence__time">0:12</span></p>
      </State>
      <State name="a share of it done: none, 2 of 4, all"><div className="g-row">{[0, 0.5, 1].map((share) => <WorkingRing key={share} icon="power" work share={share} />)}</div></State>
      <State name="not at work: it stands"><WorkingRing icon="route-plane" work={false} /></State>
    </div>
  );
}
