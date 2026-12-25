// The pages about wayPoint and the owners of the marks and the data it uses. The one file of the new pages with products' words: a licence
// and a disclaimer name whose they are, whatever plugins are there.
import type { OutLink } from '../../stage/settings.ts';
import { REPO } from '../../version.ts';

const out = (page: string, words: string, url: string): OutLink => ({ url, words, press: 'set.page', page: [page] });
/** Where the sector outlines come from. */
const SECTORS = 'https://github.com/vatsimnetwork';
const links: OutLink[] = [
  out('about-code', 'Source code on GitHub', REPO),
  out('about-releases', 'What is new in each release', `${REPO}/releases`),
  out('about-licences', 'Licences of what wayPoint ships', `${REPO}/blob/main/THIRD-PARTY-NOTICES.md`),
  out('about-page', 'The wayPoint page', 'https://crackbrain-ed.github.io/waypoint-efb/'),
  // The sector outlines are theirs, under a licence that asks for their names and a link.
  out('about-vatspy', 'VATSpy Data Project', `${SECTORS}/vatspy-data-project`),
  out('about-tracon', 'SimAware TRACON Project', `${SECTORS}/simaware-tracon-project`),
  out('about-cc', 'CC BY-SA 4.0', 'https://creativecommons.org/licenses/by-sa/4.0/'),
];
// The owners of the marks: wayPoint is none of theirs. The owners of the data: as their licences ask.
const legal = 'For flight simulation only, never for real flying. Not affiliated with vAMSYS, VATSIM, SimBrief, Navigraph or Microsoft. Airport data from OurAirports, public domain. Sector outlines adapted from the VATSpy Data Project and the SimAware TRACON Project, under CC BY-SA 4.0.';

/** What the licence of the free real flights (ODbL) asks for wherever their data is shown. */
export const REAL_CREDIT = 'Data: adsb.lol (ODbL)';

export const about = { links, legal };
