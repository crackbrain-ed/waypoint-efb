// What the catalogue does not hold of a field, by the setup step it posts to: its placeholder, the check before it is sent, and
// the words that come from the setup view. A step that is not here gets what the catalogue says of it.
import { helpOf } from './tools.ts';
import type { SetupPost } from './answer.ts';
import { KEY, SITE } from './oldNames.ts';
import { proofLine } from './setup.ts';
import type { PluginRoute, PluginSetting, SessionSite, SetupView } from './state.ts';
import { BAD_VATSIM_ID, isVatsimId } from './vatsimId.ts';

export const BAD_CEILING = 'Choose a whole number of credits from 0 to 100,000.';

const credits = (n: number | null) => (n === null ? 'not known' : n.toLocaleString('en-GB'));

export interface FieldNote {
  placeholder?: string;
  numeric?: boolean;
  /** What is wrong with a value, before it is sent. */
  bad?: (typed: string) => string | null;
  /** In the place of the catalogue's help. */
  help?: (view: SetupView) => string | undefined;
  /** In the place of the help once the service refused what is saved. */
  refused?: string;
  /** What is asked each time its row opens. It saves nothing. */
  look?: SetupPost;
  /** A quiet line under the field. */
  after?: (view: SetupView) => string | undefined;
}

const notes: Record<string, FieldNote> = {
  [SITE.planner]: { placeholder: 'Pilot ID or username', help: (view) => proofLine(view)?.text },
  [SITE.network]: { placeholder: 'VATSIM ID', numeric: true, bad: (typed) => (isVatsimId(typed) ? null : BAD_VATSIM_ID) },
  airline: { placeholder: 'https://' },
  // The source's own count of credits used, which costs nothing.
  [KEY.save]: { look: [KEY.usage], refused: 'Flightradar24 did not accept the saved key. A new one is checked with Flightradar24 before it replaces it. The token stays on this PC.' },
  [KEY.ceiling]: {
    bad: (typed) => (/^\d{1,6}$/.test(typed) && Number(typed) <= 100000 ? null : BAD_CEILING),
    help: ({ realWorld: r }) => (r?.hasKey ? `Credits left this month: ${credits(r.left)} of your ${credits(r.ceiling)}` : undefined),
    after: ({ realWorld: r }) => (!r?.hasKey ? undefined : r.fr24Last30Days === null ? 'Credits used in the last 30 days: not read from Flightradar24'
      : `Flightradar24 counts ${credits(r.fr24Last30Days)} credits used in the last 30 days`),
  },
};

const own = <T>(table: Record<string, T>, key: string): T | undefined => (Object.prototype.hasOwnProperty.call(table, key) ? table[key] : undefined);

/** The step of a setup route; null for any other. */
export const stepOf = (route?: PluginRoute): string | null => route?.route.match(/^\/api\/setup\/([a-z0-9/-]+)$/)?.[1] ?? null;
/** The site of a sign-in route. */
export const siteOf = (route?: PluginRoute) => (route?.route.match(/^\/api\/sessions\/([a-z]+)\/sign-in$/)?.[1] ?? null) as SessionSite | null;

/** A number without a note of its own is checked against the range it is declared with. */
const inRange = ({ min = 0, max = Infinity }: PluginSetting) => (typed: string) => (/^\d+$/.test(typed) && Number(typed) >= min && Number(typed) <= max ? null
  : `Choose a whole number${max === Infinity ? '' : ` from ${min} to ${max}`}.`);

export const noteOf = (setting: PluginSetting): FieldNote => own(notes, stepOf(setting.save) ?? '') ?? (setting.kind === 'number' ? { bad: inRange(setting) } : {});

/** What is asked as a row with these settings opens. */
export const looksOf = (settings: PluginSetting[] = []) => settings.flatMap((s) => noteOf(s).look ? [noteOf(s).look!] : []);

/** A plugin's "Where do I find it?", where wayPoint has one. */
export const findOf = (plugin: string): string | null => (helpOf(plugin) ? plugin : null);

/** Whether wayPoint does it now: SimBrief opened in the pilot's own browser leaves the plan to them, whatever is saved. */
export const doesIt = (setting: PluginSetting, view: SetupView) => setting.value === true && !(setting.key === 'makePlan' && view.simBriefInBrowser);
