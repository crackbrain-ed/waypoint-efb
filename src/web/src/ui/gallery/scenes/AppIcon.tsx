import { AppIcon } from '../../base/AppIcon.tsx';
import { State } from '../State.tsx';

export default function Scene() {
  const ids = window.wlAppIcons ?? [];
  return (
    <div className="g-states">
      <State name="every app"><div className="g-signs">{ids.map((id) => <AppIcon key={id} id={id} />)}</div></State>
      <State name="not running, running, failed"><div className="g-row">{(['dim', 'lit', 'failed'] as const).map((state) => <AppIcon key={state} id={ids[0]} state={state} />)}</div></State>
      <State name="an app without a drawing: the plain sign"><AppIcon id="not-drawn" /></State>
    </div>
  );
}
