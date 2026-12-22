// What belongs to the PC, in the tablet's version of the page: each place names it and says where it is done. The program
// can't tell the tablet from another one on this PC, so nothing of it is offered there; its routes stay as they are.
import { Icon } from './Icon.tsx';

/** One line in place of the control: "PIN", "On the PC." */
export const PcRow = ({ icon, title }: { icon: string; title: string }) => (
  <div className="wp-list-row">
    <span className="wp-list-row__lead"><span className="wp-icon-tile wp-icon-tile--sm" data-tint="slate"><Icon name={icon} /></span></span>
    <span className="wp-list-row__main">
      <span className="wp-list-row__title">{title}</span>
      <span className="wp-list-row__meta">On the PC.</span>
    </span>
    <span /><span className="wp-list-row__trail" />
  </div>
);

/** A card of nothing but such lines, in place of the PC's own. */
export const PcCard = ({ label, rows }: { label: string; rows: [icon: string, title: string][] }) => (
  <section className="wp-card wp-card--compact" aria-label={label}>
    {rows.map(([icon, title]) => <PcRow key={title} icon={icon} title={title} />)}
  </section>
);
