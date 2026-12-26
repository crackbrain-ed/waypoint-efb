import words from '../../../../../../design-system/line/descriptions.json';
import { JOBS } from '../jobs.ts';
import './Theme.css';

/** The theme itself: every colour with its job, and every text style. What is drawn with them has scenes of its own (SkyGround, Conditions, Line, Button, Tag, Sentence). */
const GROUPS: Record<string, string[]> = {
  ground: ['The ground and what lies on it', 'Words'], meaning: ['Colours with a meaning', 'Over the page'], drawings: ['Drawings behind the words'], charts: ['Charts, the globe and codes'],
};
export const views = [...Object.keys(GROUPS), 'text'];
export const kept: [number, number][] = [[1280, 800], [390, 844]], stillAlike = true;

export default function Scene({ view = 'ground' }: { view?: string }) {
  if (view === 'text') return (
    <div className="g-theme g-theme--words">
      {Object.keys(words.type.styles).map((name) => <p key={name} style={{ font: `var(--wl-type-${name})` }}><span>{name}</span>XEXA 18:40</p>)}
    </div>
  );
  return (
    <div className="g-theme">
      {GROUPS[view].flatMap((group) => [<h3 key={group}>{group}</h3>, ...Object.entries(JOBS[group]).map(([name, job]) => (
        <div className="g-theme__colour" key={name}><i style={{ background: `var(--wl-color-${name})` }} /><p>{name}<span>{job}</span></p></div>
      ))])}
    </div>
  );
}
