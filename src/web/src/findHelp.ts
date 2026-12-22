// "Where do I find it?": for each value Settings, Plugins or the first run asks for, one or two plain steps, the official
// page (it opens in the pilot's own browser) and a line for when it isn't there. Checked against the public pages without
// signing in, in December 2026; where a page shows its labels only after sign-in, the help says so instead of guessing.

export type FindId = 'vatsim' | 'simbrief' | 'vamsys' | 'fr24' | 'pegasus' | 'vpilot' | 'pin';

export interface FindHelpText {
  steps: string[];
  /** The official page; null where there is none for everybody (Pegasus is the airline's own). */
  link: { url: string; words: string } | null;
  cant: string;
}

export const findHelp: Record<FindId, FindHelpText> = {
  vatsim: {
    steps: [
      'Sign in at myVATSIM. Your VATSIM ID (CID) is the member number on your dashboard.',
      'It is the same number you sign in to vPilot with.',
    ],
    link: { url: 'https://my.vatsim.net', words: 'my.vatsim.net' },
    cant: "Can't find it? It is also in VATSIM's welcome email. wayPoint never needs your VATSIM password.",
  },
  simbrief: {
    steps: [
      'Sign in at SimBrief in your browser and open Account Settings: the Pilot ID is the number shown there. Your username works too.',
      "wayPoint opens SimBrief in a window of its own. Sign in there once, with your Navigraph email and password; wayPoint never sees them. Signed up with Google? Set a password with Forgot your password, or choose Use my browser instead.",
    ],
    link: { url: 'https://dispatch.simbrief.com/account', words: 'SimBrief Account Settings' },
    cant: "Can't find it? The page shows it only once you are signed in; wayPoint couldn't check its wording from outside. Type your username instead.",
  },
  vamsys: {
    steps: [
      'Sign in at vAMSYS, choose your airline, then copy the address in the browser\'s address bar.',
      'Fly for several airlines? Paste any one of them. Once you are signed in, wayPoint lists them in Settings, Plugins, and on Fly to switch between.',
    ],
    link: { url: 'https://vamsys.io/select', words: 'vamsys.io/select' },
    cant: "Can't find it? The airline list shows only after sign-in, so wayPoint couldn't check it from outside. Your airline's Discord or website links its vAMSYS page.",
  },
  fr24: {
    steps: [
      'Sign in at the Flightradar24 API site and open key management. An Explorer plan or higher gives a key.',
      'Copy the key as soon as it is shown: it may be shown only once.',
    ],
    link: { url: 'https://fr24api.flightradar24.com', words: 'fr24api.flightradar24.com' },
    cant: "No key? It is optional: wayPoint uses adsb.lol, which needs none. The key's page shows only after sign-in, so its exact wording is unchecked.",
  },
  pegasus: {
    steps: [
      "Pegasus comes from your airline: get it from its download page or Discord.",
      'Once it is installed, wayPoint finds it by itself.',
    ],
    link: null,
    cant: "Can't find it? Ask in your airline's Discord: each airline gives its own download.",
  },
  vpilot: {
    steps: [
      "vPilot is VATSIM's pilot client. Install it, then press the switch here: wayPoint's plugin goes in with one press.",
    ],
    link: { url: 'https://vpilot.rosscarlson.dev', words: 'vpilot.rosscarlson.dev' },
    cant: "Can't find it after installing? Start vPilot once, then come back here.",
  },
  pin: {
    steps: ['You set the PIN here: 4 to 8 digits.', 'It is asked only by phones and tablets on your Wi-Fi, never on this PC.'],
    link: null,
    cant: 'Forgot it? Set a new one here; phones and tablets then sign in again.',
  },
};

/** The hosts the links may go to: the official pages, over https, and nothing else. */
export const findHosts = ['my.vatsim.net', 'dispatch.simbrief.com', 'vamsys.io', 'fr24api.flightradar24.com', 'vpilot.rosscarlson.dev'];

/** The link of a help, or null for one that leads anywhere else. */
export function findLink({ link }: FindHelpText): FindHelpText['link'] {
  if (!link) return null;
  try {
    const { protocol, hostname } = new URL(link.url);
    return protocol === 'https:' && findHosts.includes(hostname) ? link : null;
  } catch {
    return null;
  }
}
