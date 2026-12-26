import { WindArrow } from '../../line/WindArrow.tsx';
import { State } from '../State.tsx';

const KT = [3, 8, 20, 35, 60];
/** By strength, by direction, with gusts, planned and old: beside words, and in the sky. */
export default function Scene() {
  return (
    <div className="g-states">
      <State name="By strength: none under 4 kt, then one to four heads"><div className="g-row">{KT.map((kt) => <span className="g-row" key={kt}><WindArrow toDeg={90} kt={kt} label={`From 270°, ${kt} kt`} />{kt} kt</span>)}</div></State>
      <State name="By direction"><div className="g-row">{[0, 45, 90, 135, 180, 225, 270, 315].map((to) => <span className="g-row" key={to}><WindArrow toDeg={to} kt={20} label={`To ${to}°, 20 kt`} />{to}°</span>)}</div></State>
      <State name="Gusts, planned, old"><div className="g-row"><WindArrow toDeg={120} kt={12} gustKt={22} label="From 300°, 12 kt, gusts 22" />gusts<WindArrow toDeg={120} kt={12} plan label="From 300°, 12 kt, plan" />plan<WindArrow toDeg={120} kt={12} old label="From 300°, 12 kt, 5 min old" />old</div></State>
      <State name="In the sky">
        <svg width="100%" height="220" aria-hidden="true">
          {KT.map((kt, i) => <WindArrow key={kt} toDeg={90} kt={kt} sky={{ x: 40 + i * 70, y: 24, nth: i }} move />)}
          {KT.map((kt, i) => <WindArrow key={kt} toDeg={250} kt={kt} gustKt={kt + 10} sky={{ x: 40 + i * 70, y: 80, nth: i }} move />)}
          {KT.map((kt, i) => <WindArrow key={kt} toDeg={90} kt={kt} plan sky={{ x: 40 + i * 70, y: 140, nth: i }} move />)}
          {KT.map((kt, i) => <WindArrow key={kt} toDeg={90} kt={kt} old sky={{ x: 40 + i * 70, y: 190, nth: i }} />)}
        </svg>
      </State>
    </div>
  );
}

export function check(): string[] {
  const n = document.querySelectorAll('.wl-wind-arrow').length;
  return n === 4 + 8 + 3 + 4 * 4 ? [] : [`${n} arrows are drawn`];
}
