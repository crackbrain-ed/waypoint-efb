import book from '../../../../../../design-system/line/scenes/logbook.json';
import data from '../../../../../../design-system/line/scenes/insights.json';
import { Button } from '../../base/Button.tsx';
import { Sentence } from '../../base/Sentence.tsx';
import { FlightList, type ListedFlight } from '../../data/FlightList.tsx';
import { apart } from '../apart.ts';
import { AnswersPart, type AnswersData } from '../answersPart.tsx';
import { BookPage, checkBook, type BookFrame } from '../bookPage.tsx';
import { FocusPart, type FocusData } from '../focusPart.tsx';
import { HeroPart, type HeroData } from '../heroPart.tsx';
import { GoPart, type GoData } from '../goPart.tsx';
import { BroughtInPart, How, nothing, OfferPart, type BroughtIn, type HowFacts, type HowWords, type Offer } from '../bookParts.tsx';

/** Insights whole, from data that was worked out once. pages/logbook/homeScene.test.ts holds the data to the page. */
interface Last extends HeroData { presses: { flight: string; open: string } }
interface Drawn {
  working?: { rests: boolean; says: string; left: string };
  last?: Last;
  focus?: FocusData;
  answers?: AnswersData;
  go?: GoData | null;
  how?: HowFacts & { link: string };
  start?: string;
  first?: { says: string; scores: { title: string; none: string }; coming: { title: string; rows: { name: string; when: string }[] }; offer: Offer };
  imported?: { says: string; name: string; rows: ListedFlight[]; broughtIn: BroughtIn };
}
const { frame, measured } = book as unknown as { frame: BookFrame; measured: HowWords }, drawn = data as unknown as Record<string, Drawn>;

export const views = Object.keys(drawn);
/** Only the wind along the way moves, and it keeps its still picture itself. */
export const stillElsewhere = true;
/** Every view is measured at every size. The pictures of the main one are kept at all, of the others wide, narrow and on a phone. */
export const kept = Object.fromEntries(views.filter((v) => v !== 'last').map((v) => [v, [[1280, 800], [390, 844]] as [number, number][]]));

const Flown = ({ presses, ...last }: Last) => (
  <HeroPart last={last} head={last.head} wire="ins.last" headId="last-flight">
    <div className="wl-page-insights__presses">
      <Button kind="quiet" press="ins.last.flight" onPress={nothing}>{presses.flight}</Button>
      <Button kind="quiet" press="ins.last.open" onPress={nothing}>{presses.open}</Button>
    </div>
  </HeroPart>
);

export default function Scene({ view = 'last' }: { view?: string }) {
  const { working, last, focus, answers, go, how, start, first, imported } = drawn[view], begin = start && <div><Button press="log.start" onPress={nothing}>{start}</Button></div>;
  return (
    <BookPage frame={frame} tab="home">
      {working && <div className="wl-page-logbook__group" data-v="log.waiting"><Sentence tone={working.rests ? 'plain' : 'working'} icon="logbook">{working.says}</Sentence><p className="wl-page-logbook__quiet">{working.left}</p></div>}
      {last && <div className="wl-page-logbook"><Flown {...last} />{focus && <FocusPart {...focus} />}{go && <GoPart {...go} />}{answers && <AnswersPart {...answers} />}</div>}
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
              <ul>{first.coming.rows.map((r) => <li className="wl-page-insights__coming" data-when key={r.name}><span className="wl-page-logbook__quiet">{r.when}</span><b>{r.name}</b></li>)}</ul>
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
/** Besides what every tab is held to: no word of the last flight is cut, runs into its strip or lies on another. */
export function check(): string[] {
  const wrong = [...checkBook(), ...apart()], landing = document.querySelector('.wl-page-insights__landing'), edge = landing?.getBoundingClientRect().right ?? Infinity;
  const over = [...landing?.querySelectorAll('*') ?? []].filter((e) => !e.closest('.wl-said') && e.getBoundingClientRect().right > edge + 1);
  wrong.push(...over.slice(0, 1).map((e) => `"${e.textContent!.slice(0, 40)}" reaches ${Math.round(e.getBoundingClientRect().right - edge)} px out of the landing's column`));
  const wordsOf = (e: Element) => { const own = document.createRange(); own.selectNodeContents(e); return own.getBoundingClientRect(); };
  for (const row of document.querySelectorAll('.wl-usual-strip')) {
    const [name, strip, figure] = row.children, room = strip.getBoundingClientRect(), says = wordsOf(figure);
    if (wordsOf(name).right > room.left || says.left < room.right) wrong.push(`the words of "${name.textContent}" touch its strip`);
    if (says.height > 24) wrong.push(`the figure of "${name.textContent}" breaks`);
  }
  return wrong;
}
