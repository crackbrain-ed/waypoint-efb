import { measured } from '../../stage/insights/measured.ts';
import { HowMeasured, type HowMeasuredProps } from '../../ui/data/HowMeasured.tsx';

/** "How measured", the same on every tab. `link`: other words on the link. */
export const Measured = ({ title, measure, link = measured.link }: Pick<HowMeasuredProps, 'title' | 'measure'> & { link?: string }) => (
  <HowMeasured label={link} title={title} measure={measure} words={measured.words} close={measured.close} press="log.measured" />
);
