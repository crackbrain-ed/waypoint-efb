import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights.json';
import { Button } from '../../base/Button.tsx';
import { LeadValue } from '../../base/LeadValue.tsx';
import { Sentence } from '../../base/Sentence.tsx';
import { Value } from '../../base/Value.tsx';
import { FlightList, type ListedFlight } from '../../data/FlightList.tsx';
import { ProfileChart, type ProfileChartProps } from '../../data/ProfileChart.tsx';
import { ScoreBar, type ScoreBarProps } from '../../data/ScoreBar.tsx';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { FocusPart, FormPart, NextPart, type FormData } from '../formPart.tsx';
import { Last20Part, type Last20Data } from '../last20Part.tsx';
import { PassportPart, RhythmPart, type PassportData } from '../passportPart.tsx';
import { BroughtInPart, How, nothing, OfferPart, type BroughtIn, type HowFacts, type HowWords, type Offer } from '../bookParts.tsx';

/** Insights whole, from data that was worked out once. pages/logbook/homeScene.test.ts holds the data to the page. */
interface Last {
  head: string; open: string; say: string | null; noProfile: string | null; score: ScoreBarProps | null; profile: ProfileChartProps | null;
  lead: { figure: string | null; unit?: string; sign?: string };
  small: { id: string; label: string; figure: string | null; unit?: string; sign?: string; under?: { text: string } }[];
  notes: { kind: string; name: string; text: string }[];
}
interface Drawn {
  last?: Last;
  last20?: Last20Data;
  habits?: FormData;
  been?: PassportData;
  how?: HowFacts & { link: string };
  start?: string;
  first?: { says: string; scores: { title: string; none: string }; coming: { title: string; rows: { name: string; when: string }[] }; offer: Offer };
  imported?: { says: string; name: string; rows: ListedFlight[]; broughtIn: BroughtIn };
}
const { frame, measured } = book as unknown as { frame: BookFrame; measured: HowWords }, drawn = data as unknown as Record<string, Drawn>;

export const views = Object.keys(drawn);
/** Every view is measured at every size. The pictures of the main one are kept at all, of the others wide, narrow and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'last').map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

const Flown = ({ head, open, say, noProfile, score, profile, lead, small, notes }: Last) => (
  <section className="wl-page-logbook__all wl-page-insights__last" aria-labelledby="last-flight">
    <div className="wl-page-insights__landing">
      <h2 className="wl-page-logbook__quiet" id="last-flight" data-v="ins.last.head">{head}</h2>
      <LeadValue wire="ins.g" figure={lead.figure} unit={lead.unit} state={lead.sign ? 'sign' : 'ok'} sign={lead.sign} />
      {say && <div data-v="ins.last.say"><Sentence>{say}</Sentence></div>}
      {small.length > 0 && <ul className="wl-page-insights__small">{small.map(({ id, ...f }) => <li key={id}><Value wire="ins.last.answers" {...f} state={f.sign ? 'sign' : 'ok'} /></li>)}</ul>}
    </div>
    {score && <div className="wl-page-insights__score" data-v="ins.last.ring"><div data-v="ins.last.parts"><ScoreBar {...score} /></div></div>}
    <div className="wl-page-insights__wide" data-v="ins.last.profile">{profile ? <ProfileChart {...profile} /> : <p>{noProfile}</p>}</div>
    <div className="wl-page-insights__wide wl-page-insights__foot">
      {notes.length > 0 && <div className="wl-page-insights__notes" data-v="ins.last.notes">{notes.map((n) => <p key={n.kind}><b>{n.name}</b> {n.text}</p>)}</div>}
      <Button kind="quiet" press="ins.last.open" onPress={nothing}>{open}</Button>
    </div>
  </section>
);

export default function Scene({ view = 'last' }: { view?: string }) {
  const { last, last20, habits, been, how, start, first, imported } = drawn[view], begin = start && <div><Button press="log.start" onPress={nothing}>{start}</Button></div>;
  return (
    <BookPage frame={frame} tab="home">
      {last && <div className="wl-page-logbook"><Flown {...last} />{last20 && <Last20Part {...last20} />}{habits && <><FormPart {...habits.form} /><FocusPart {...habits.focus} /><NextPart {...habits.next} /></>}{been && <><PassportPart {...been.passport} /><RhythmPart {...been.rhythm} /></>}</div>}
      {how && <div data-v="ins.how"><div data-v="ins.g.how"><How title={how.title} measure={how.measure} said={{ ...measured, link: how.link }} /></div></div>}
      {first && (
        <>
          <div className="wl-page-logbook__group" data-v="ins.first"><Sentence>{first.says}</Sentence>{begin}</div>
          <div className="wl-page-logbook">
            <section className="wl-page-logbook__wide wl-page-insights__section" aria-labelledby="first-scores">
              <h2 className="wl-page-logbook__title" id="first-scores">{first.scores.title}</h2>
              <p className="wl-page-insights__empty">{first.scores.none}</p>
            </section>
            <section className="wl-page-logbook__narrow wl-page-insights__section" aria-labelledby="first-coming">
              <h2 className="wl-page-logbook__title" id="first-coming">{first.coming.title}</h2>
              <ul>{first.coming.rows.map((r) => <li className="wl-page-insights__coming" key={r.name}><span>{r.name}</span><span className="wl-page-logbook__quiet">{r.when}</span></li>)}</ul>
            </section>
          </div>
          <OfferPart {...first.offer} />
        </>
      )}
      {imported && (
        <>
          <div data-v="ins.imported"><Sentence>{imported.says}</Sentence></div>
          <section aria-label={imported.name} data-v="log.imported"><FlightList rows={imported.rows} press="log.open" onOpen={nothing} /></section>
          <BroughtInPart {...imported.broughtIn} words={measured} />
          {begin}
        </>
      )}
    </BookPage>
  );
}
/** Besides what every tab is held to: nothing of the landing reaches into the score beside it. */
export function check(): string[] {
  const landing = document.querySelector('.wl-page-insights__landing'), edge = landing?.getBoundingClientRect().right ?? Infinity;
  const over = [...landing?.querySelectorAll('*') ?? []].filter((e) => !e.closest('.wl-said') && e.getBoundingClientRect().right > edge + 1);
  return [...checkBook(), ...over.slice(0, 1).map((e) => `"${e.textContent!.slice(0, 40)}" reaches ${Math.round(e.getBoundingClientRect().right - edge)} px out of the landing's column`)];
}
