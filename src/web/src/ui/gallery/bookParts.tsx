import { Button } from '../base/Button.tsx';
import { Doors, type Opening } from '../base/Door.tsx';
import { Sentence } from '../base/Sentence.tsx';
import { Value } from '../base/Value.tsx';
import { HowMeasured, type HowMeasuredProps } from '../data/HowMeasured.tsx';

/** What several scenes of the Logbook draw: how it is measured, and the history of the network in its two forms. */
interface Fact { id: string; label: string; figure: string | null; unit?: string; sign?: string }
interface Press { press: string; text: string }
interface Step { reading?: { text: string; share?: number; count: string }; lines: string[]; alert?: string; caption?: string; facts?: Fact[]; main?: Press; leave?: Press }
export type HowFacts = Pick<HowMeasuredProps, 'title' | 'measure'>;
export interface HowWords { link: string; close: string; words: HowMeasuredProps['words'] }
export type Offer = Step & { title: string; body: string };
export interface BroughtIn { title: string; lines: string[]; facts: Fact[]; again: Press; how: HowFacts; ask: string }

export const nothing = () => {};
export const How = ({ said, ...how }: HowFacts & { said: HowWords }) => <HowMeasured label={said.link} {...how} words={said.words} close={said.close} press="log.measured" />;
/** The numbers that open their flights, as the page draws them. */
export interface Way extends Opening { set: string }
export const Numbers = ({ text, ways }: { text: string; ways?: readonly Way[] }) => <Doors text={text} ways={ways} press="fs.open" onOpen={nothing} />;
export const withNumbers = <Cell extends { text: string; ways?: readonly Way[] }, Row extends { cells: readonly Cell[] }>(rows: readonly Row[]) =>
  rows.map((row) => ({ ...row, cells: row.cells.map(({ ways, ...cell }) => ({ ...cell, ...(ways?.length && { drawn: <Numbers text={cell.text} ways={ways} /> }) })) }));
export const drawnNumbers = (text: string | null | undefined, ways: readonly Way[] = []) => (text && ways.length ? { drawn: <Numbers text={text} ways={ways} /> } : {});
export type Shown = Record<string, { text: string; name: string; set: string }[]>;
export const Shows = ({ ways = [] }: { ways?: Shown[string] }) => ways.map(({ text, name, set }) => <Button kind="link" beside press="fs.open" name={name} onPress={nothing} key={set}>{text}</Button>);
const Facts = ({ facts }: { facts: Fact[] }) => <ul className="wl-page-logbook__facts">{facts.map(({ id, ...f }) => <li className="wl-page-logbook__fact" key={id}><Value wire="hist.facts" {...f} state={f.sign ? 'sign' : 'ok'} /></li>)}</ul>;
const Steps = ({ reading, lines, alert, caption, facts }: Step) => (
  <>
    {reading && <div className="wl-page-logbook__reading" data-act="act.history"><Sentence tone="working" icon="import" share={reading.share}>{reading.text}</Sentence><span className="wl-page-logbook__quiet">{reading.count}</span></div>}
    {lines.map((text) => <p key={text}>{text}</p>)}
    {alert && <Sentence tone="caution" icon="needs-you">{alert}</Sentence>}
    {caption && <h3 className="wl-page-logbook__quiet">{caption}</h3>}
    {facts && <Facts facts={facts} />}
  </>
);
const press = ({ press: id, text }: Press, kind: 'quiet' | 'link' = 'quiet') => <Button kind={kind} press={id} onPress={nothing}>{text}</Button>;

export const BroughtInPart = ({ words, ...broughtIn }: BroughtIn & { words: HowWords }) => (
  <section className="wl-page-logbook__group" aria-label={broughtIn.title} data-v="hist.in">
    <div className="wl-page-logbook__head"><h2 className="wl-page-logbook__title">{broughtIn.title}</h2><How {...broughtIn.how} said={words} /></div>
    {broughtIn.lines.map((text) => <p className="wl-page-logbook__text" key={text}>{text}</p>)}
    <Facts facts={broughtIn.facts} />
    <div className="wl-page-logbook__presses">{press(broughtIn.again)}<Button kind="link" press="hist.ask" onPress={nothing}>{broughtIn.ask}</Button></div>
  </section>
);
export const OfferPart = ({ previewed, ...offer }: Offer & { previewed?: boolean }) => (
  <section className="wl-page-logbook__group" aria-label={offer.title} data-v="hist.offer">
    <h2 className="wl-page-logbook__title">{offer.title}</h2>
    <p className="wl-page-logbook__text">{offer.body}</p>
    <div className="wl-page-logbook__group" data-v={previewed ? 'hist.preview' : undefined}><Steps {...offer} /></div>
    <div className="wl-page-logbook__presses">{offer.main && press(offer.main)}{offer.leave && press(offer.leave, 'link')}</div>
  </section>
);
