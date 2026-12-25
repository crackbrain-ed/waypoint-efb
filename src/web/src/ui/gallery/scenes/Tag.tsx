import { Tag } from '../../base/Tag.tsx';
import { State } from '../State.tsx';

export default function Scene() {
  return (
    <div className="g-states">
      <State name="your turn"><Tag tone="turn">Your turn</Tag></State>
      <State name="plain"><div className="g-row"><Tag>plan</Tag><Tag>likely</Tag><Tag>STD</Tag></div></State>
      <State name="muted: not read"><Tag tone="muted">not read</Tag></State>
      <State name="long text"><Tag>likely, from the outline of the next sector and the time the plan gives for it</Tag></State>
      <State name="caution"><Tag tone="caution">QNH 1013</Tag></State>
      <State name="caution with its sign"><Tag tone="caution" icon="gauge">QNH 1013</Tag></State>
    </div>
  );
}
