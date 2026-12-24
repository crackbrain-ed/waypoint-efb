import { Icon } from '../../base/Icon.tsx';
import { State } from '../State.tsx';

export default function Scene() {
  return (
    <div className="g-states">
      <State name="every sign"><div className="g-signs">{(window.wlIcons ?? []).map((name) => <Icon key={name} name={name} />)}</div></State>
      <State name="small, normal, large"><div className="g-row"><Icon name="flight" size={18} /><Icon name="flight" /><Icon name="flight" size={30} /></div></State>
      <State name="a name nobody drew: the plain sign"><Icon name="not-drawn" /></State>
      <State name="alone, with a spoken name"><Icon name="lock" label="Locked" /></State>
    </div>
  );
}
