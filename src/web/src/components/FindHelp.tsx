import { findHelp, type FindId } from '../findHelp.ts';
import { Icon } from './Icon.tsx';
import { PcLink } from './OnThePc.tsx';

/** "Where do I find it?" under a field: closed until pressed, then the steps, the official page and a "can't find it?" line. */
export function FindHelp({ id }: { id: FindId }) {
  const help = findHelp[id];
  return (
    <details className="wp-find-help" data-help={id}>
      <summary className="wp-find-help__summary"><Icon name="search" />Where do I find it?</summary>
      <div className="wp-find-help__body">
        <ol className="wp-find-help__steps">{help.steps.map((s) => <li key={s}>{s}</li>)}</ol>
        {help.link && (
          <p className="wp-find-help__link">
            {__TABLET__ ? <PcLink page={[`help-${id}`]}><Icon name="external" />{help.link.words}</PcLink>
              : <a href={help.link.url} target="_blank" rel="noreferrer"><Icon name="external" />{help.link.words}</a>}
          </p>
        )}
        <p className="wp-find-help__cant">{help.cant}</p>
      </div>
    </details>
  );
}
