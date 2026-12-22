import { useId, useState } from 'react';
import { lineIcon, type BriefBoxView } from '../brief.ts';
import type { BriefLine } from '../state.ts';
import { Icon } from './Icon.tsx';
import { Rows } from './LegBoxes.tsx';
import { PcLink } from './OnThePc.tsx';

export function BriefLines({ lines }: { lines: BriefLine[] }) {
  return lines.map((l) => (
    <li key={`${l.id} ${l.text}`} data-warn={l.warn ? '' : undefined}><Icon name={lineIcon(l)} /><span>{l.before}{l.strong && <b>{l.strong}</b>}{l.text}</span></li>
  ));
}

/** The flight brief, the arrival brief and the flight summary: one box in one place, as lines or as figures. */
export function BriefBox({ brief }: { brief: BriefBoxView }) {
  const list = useId();
  const [open, setOpen] = useState(false);
  const { title, lines, rows, foot, ofp } = brief;
  const more = lines?.flatMap((l) => l.more ?? []) ?? [];
  return (
    <section className={lines ? 'ol-box ol-brief' : 'ol-box'}>
      <h2 className="ol-box__title"><Icon name="note" />{title}</h2>
      {lines ? (
        <ul id={list} aria-label={title}>
          <BriefLines lines={lines} />
          {open && more.map((text) => <li key={text} data-warn=""><Icon name={/^Thunder/.test(text) ? 'storm' : 'turbulence'} /><span>{text}</span></li>)}
        </ul>
      ) : <Rows rows={rows} label={title} tight />}
      {foot && <p className="ol-brief__foot">{foot}</p>}
      {(ofp || more.length > 0) && (
        <div className="ol-brief__go">
          {more.length > 0 && <button type="button" className="wp-button wp-button--ghost wp-button--sm" aria-expanded={open} aria-controls={list} onClick={() => setOpen(!open)}>
            {open ? 'Show fewer warnings' : `${more.length} more ${more.length === 1 ? 'warning' : 'warnings'} on your route`}</button>}
          {__TABLET__ ? ofp && <PcLink page={brief.ofpPage!}>Open the OFP</PcLink> : ofp && <a className="wp-button wp-button--ghost wp-button--sm" href={ofp} target="_blank" rel="noreferrer">Open the OFP</a>}
        </div>
      )}
    </section>
  );
}
