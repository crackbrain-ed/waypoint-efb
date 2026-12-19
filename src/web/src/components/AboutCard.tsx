import { useState } from 'react';
import { postRestartToUpdate } from '../answer.ts';
import type { UpdateView } from '../state.ts';
import { Icon } from './Icon.tsx';
import { wordsOf } from './PinFields.tsx';
import { REPO, VERSION } from '../version.ts';

const links: [string, string][] = [
  ['Source code on GitHub', REPO],
  ['What is new in each release', `${REPO}/releases`],
  ['Licences of what wayPoint ships', `${REPO}/blob/main/THIRD-PARTY-NOTICES.md`],
  ['Report a problem', `${REPO}/issues`],
  ['The wayPoint page', 'https://crackbrain-ed.github.io/waypoint-efb/'],
];

/** What the header's place line adds while an update waits; null when none does. */
export const updateLine = (update: UpdateView | undefined) => (update?.ready ? `Version ${update.ready} is ready` : null);

/** The update line: a version ready with its Restart, or, outside the installer, where updates come from. */
function UpdateRow({ update, restart }: { update: UpdateView | undefined; restart: () => Promise<unknown> }) {
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [restarting, setRestarting] = useState(false);
  if (!update) return null;
  if (!update.installed) {
    return (
      <p className="wp-about__update">
        Updates come with the installer. <a href={`${REPO}/releases`} target="_blank" rel="noreferrer"><Icon name="external" />Get it from the releases</a>
      </p>
    );
  }
  if (!update.ready) return null;
  const go = async () => {
    setBusy(true);
    setError(null);
    try {
      await restart();
      setRestarting(true);
    } catch (e) {
      setError(wordsOf(e));
    } finally {
      setBusy(false);
    }
  };
  return (
    <div className="wp-about__update" role="status">
      <p>Version <span className="fx-mono">{update.ready}</span> is ready · Restart to update</p>
      <button type="button" className="wp-button wp-button--primary wp-button--sm" disabled={busy || restarting} onClick={() => void go()}>
        <Icon name="refresh" />{restarting ? 'Restarting…' : 'Restart'}
      </button>
      {error && <p className="wp-field__error">{error}</p>}
    </div>
  );
}

/** Settings › About: what wayPoint is, its version and updates, where its code lives and whose data it uses. */
export function AboutCard({ update, restart = postRestartToUpdate }: { update?: UpdateView; restart?: () => Promise<unknown> }) {
  return (
    <section className="wp-card wp-about" aria-label="About wayPoint">
      <div className="wp-about__head">
        <svg className="wp-mark wp-about__mark" aria-hidden="true"><use href="#wp-mark" /></svg>
        <div>
          <p className="wp-about__name">wayPoint EFB</p>
          <p className="wp-about__version">Version <span className="fx-mono">{VERSION}</span> · MIT licence</p>
        </div>
      </div>
      <UpdateRow update={update} restart={restart} />
      <ul className="wp-about__links">
        {links.map(([words, url]) => (
          <li key={url}><a href={url} target="_blank" rel="noreferrer"><Icon name="external" />{words}</a></li>
        ))}
      </ul>
      <p className="wp-about__note">For flight simulation only, never for real flying. Not affiliated with vAMSYS, VATSIM, SimBrief, Navigraph or Microsoft. Airport data from OurAirports, public domain. Sector outlines adapted from the <a href="https://github.com/vatsimnetwork/vatspy-data-project" target="_blank" rel="noreferrer">VATSpy Data Project</a> and the <a href="https://github.com/vatsimnetwork/simaware-tracon-project" target="_blank" rel="noreferrer">SimAware TRACON Project</a>, under <a href="https://creativecommons.org/licenses/by-sa/4.0/" target="_blank" rel="noreferrer">CC BY-SA 4.0</a>.</p>
    </section>
  );
}
