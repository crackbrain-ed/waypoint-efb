import { AwayMark } from '../../line/AwayMark.tsx';
import { State } from '../State.tsx';

export default function Scene() {
  const place = { x: 90, top: 10, bottom: 78, words: { x: 90, y: 96, text: 'be back here', anchor: 'middle' as const } };
  return (
    <div className="g-states">
      <State name="where the pilot has to be back"><svg width="180" height="104"><AwayMark {...place} /></svg></State>
      <State name="under three minutes"><svg width="180" height="104"><AwayMark {...place} soon /></svg></State>
    </div>
  );
}
