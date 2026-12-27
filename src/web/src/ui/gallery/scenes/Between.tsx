import { Between } from '../../weather/Between.tsx';
import { State } from '../State.tsx';

export default function Scene() {
  return (
    <div className="g-states">
      <State name="Distance and time"><Between nm="190 NM" time="about 0:40 h" /></State>
      <State name="A long way"><Between nm="5,412 NM" time="about 11:25 h" /></State>
      <State name="No time known"><Between nm="190 NM" /></State>
      <State name="No distance known"><Between time="about 0:40 h" /></State>
    </div>
  );
}
