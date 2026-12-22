import { useContext, useState } from 'react';
import { postUpdate, type UpdatePress } from '../answer.ts';
import type { UpdateView } from '../state.ts';
import { DOWNLOAD, updateWords } from '../update.ts';
import { ReportContext } from '../useReport.ts';
import { formatTime } from '../viewModel.ts';
import { Icon } from './Icon.tsx';
import { PcLink } from './OnThePc.tsx';
import { PcRow } from './PcOnly.tsx';
import { wordsOf } from './PinFields.tsx';
import { Reading } from './Reading.tsx';
import { tooEarly, useWait, type Wait } from '../wait.ts';
import { BUILD, REPO, VERSION } from '../version.ts';

const links: [string, string][] = [
  ['Source code on GitHub', REPO],
  ['What is new in each release', `${REPO}/releases`],
  ['Licences of what wayPoint ships', `${REPO}/blob/main/THIRD-PARTY-NOTICES.md`],
  ['The wayPoint page', 'https://crackbrain-ed.github.io/waypoint-efb/'],
];

/** The same as presses in the tablet, by the program's names. The ones the note has inside its words are among them. */
const pages: [string, string][] = __TABLET__ ? [
  ['about-code', links[0][0]], ['about-releases', links[1][0]], ['about-licences', links[2][0]], ['about-page', links[3][0]],
  ['about-vatspy', 'VATSpy Data Project'], ['about-tracon', 'SimAware TRACON Project'], ['about-cc', 'CC BY-SA 4.0'],
] : [];

/** The update line: whether a newer wayPoint is out, how to get it, and Check now. */
function UpdateRow({ update, flying, onDevice, press }: { update: UpdateView; flying: boolean; onDevice: boolean; press: (what: UpdatePress) => Promise<unknown> }) {
  const [busy, setBusy] = useState<UpdatePress | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [early, setEarly] = useState<Wait | null>(null);
  const waits = useWait(early);
  const go = async (what: UpdatePress) => {
    setBusy(what);
    setError(null);
    try {
      await press(what);
    } catch (e) {
      const wait = tooEarly(e);
      if (wait) setEarly(wait);
      else setError(wordsOf(e));
    } finally {
      setBusy(null);
    }
  };
  const { state } = update;
  const { title, body } = updateWords(update);
  const says = state === 'newer' ? `${title}. ${flying ? 'It can wait until after the flight.' : body}`
    : state === 'installing' ? `Getting wayPoint ${update.version}. It closes and starts again by itself.`
      : state === 'ready' ? `Version ${update.version} is ready. ${flying ? 'It can wait until after the flight.' : 'Restart to update.'}`
        : update.couldNotCheck ? null : state === 'latest' ? 'This is the latest version.' : state === 'ahead' ? 'This build is newer than the published one.' : null;
  const install = (words: string) => onDevice ? <p>wayPoint is updated on the PC.</p> : (
    <button type="button" className="wp-button wp-button--primary wp-button--sm" disabled={!!busy} onClick={() => void go('install')}><Icon name="refresh" />{words}</button>
  );
  return (
    <div className="wp-about__update" role="status">
      {says && <p>{says}</p>}
      {!flying && state === 'newer' && (update.inApp ? install('Update and restart')
        : __TABLET__ ? <PcLink page={['download']}><Icon name="external" />Open the download page</PcLink>
        : <a href={DOWNLOAD} target="_blank" rel="noreferrer"><Icon name="external" />Open the download page</a>)}
      {!flying && state === 'ready' && install('Restart')}
      {update.couldNotCheck && <p>{waits ? "Couldn't check." : "Couldn't check. Try again later."}</p>}
      {state !== 'installing' && state !== 'ready' && (
        <>
          {update.checkedAt && <p className="wp-about__version">Last checked <span className="fx-mono">{formatTime(update.checkedAt)}</span></p>}
          {!onDevice && (waits ? <p className="wp-read-line__wait">{waits}</p> :
            <button type="button" className="wp-button wp-button--sm" disabled={!!busy} aria-busy={busy === 'check' || undefined} onClick={() => void go('check')}>{busy === 'check' ? <Reading id="update" inside /> : 'Check now'}</button>
          )}
        </>
      )}
      {error && <p className="wp-field__error">{error}</p>}
    </div>
  );
}

/** Settings › About: what wayPoint is, its version and updates, where its code lives and whose data it uses. */
export function AboutCard({ update, flying = false, onDevice = false, press = postUpdate }: {
  update?: UpdateView; flying?: boolean; onDevice?: boolean; press?: (what: UpdatePress) => Promise<unknown>;
}) {
  const { open } = useContext(ReportContext);
  return (
    <section className="wp-card wp-about" aria-label="About wayPoint">
      <div className="wp-about__head">
        <svg className="wp-mark wp-about__mark" aria-hidden="true"><use href="#wp-mark" /></svg>
        <div>
          <p className="wp-about__name">wayPoint EFB</p>
          <p className="wp-about__version">Version <span className="fx-mono">{VERSION}</span> · build {BUILD} · MIT licence</p>
        </div>
      </div>
      {__TABLET__ ? <PcRow icon="refresh" title="Updates of wayPoint" /> : update && <UpdateRow update={update} flying={flying} onDevice={onDevice} press={press} />}
      <div className="wp-about__update">
        <button type="button" className="wp-button wp-button--sm" onClick={() => open('problem')}>Report a problem</button>
        <button type="button" className="wp-button wp-button--sm" onClick={() => open('idea')}>Suggest an improvement</button>
      </div>
      <ul className="wp-about__links">
        {__TABLET__ ? pages.map(([name, words]) => (
          <li key={name}><PcLink page={[name]}><Icon name="external" />{words}</PcLink></li>
        )) : links.map(([words, url]) => (
          <li key={url}><a href={url} target="_blank" rel="noreferrer"><Icon name="external" />{words}</a></li>
        ))}
      </ul>
      {__TABLET__ ? <p className="wp-about__note">For flight simulation only, never for real flying. Not affiliated with vAMSYS, VATSIM, SimBrief, Navigraph or Microsoft. Airport data from OurAirports, public domain. Sector outlines adapted from the VATSpy Data Project and the SimAware TRACON Project, under CC BY-SA 4.0.</p>
      : <p className="wp-about__note">For flight simulation only, never for real flying. Not affiliated with vAMSYS, VATSIM, SimBrief, Navigraph or Microsoft. Airport data from OurAirports, public domain. Sector outlines adapted from the <a href="https://github.com/vatsimnetwork/vatspy-data-project" target="_blank" rel="noreferrer">VATSpy Data Project</a> and the <a href="https://github.com/vatsimnetwork/simaware-tracon-project" target="_blank" rel="noreferrer">SimAware TRACON Project</a>, under <a href="https://creativecommons.org/licenses/by-sa/4.0/" target="_blank" rel="noreferrer">CC BY-SA 4.0</a>.</p>}
    </section>
  );
}
