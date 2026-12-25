import { measured } from '../../stage/insights/measured.ts';
import { HowMeasured, type HowMeasuredProps } from '../../ui/data/HowMeasured.tsx';

/** "How measured", the same on every tab. */
export const Measured = ({ title, measure }: Pick<HowMeasuredProps, 'title' | 'measure'>) => (
  <HowMeasured label={measured.link} title={title} measure={measure} words={measured.words} close={measured.close} press="log.measured" />
);
