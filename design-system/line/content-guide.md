# Words

Short, plain, second person. These are the rules for every sentence of the pages. `src/web/src/wire/lineWords.test.ts` holds what a machine can see of them; the rest is for the reviewer.

## What a sentence is

1. A sentence says a fact, an ask or a state. If it could stand in any other product, it goes: no slogan, no "Welcome", no praise, no "Processing".
2. Say what happens and to what: "SimBrief makes the plan.", not "Processing".
3. A stage has one sentence, and it stands under the values. Of several that have something to say, the most urgent is said: a failed thing, your turn, a caution, what is at work, then a plain fact. With nothing to say there is none.
4. **Your turn** is followed by the one thing to do: "Tick the box on VATSIM's page."
5. A fault says what is wrong; its fix is the button: "Pegasus didn't start." with "Start it again".
6. A button is a verb and its object: "Open Pegasus", "Step away", "Keep flying". A dangerous answer is never the filled button.
7. A step of an action is named the same way, a verb and its object: "Read the plan", "Fill in the form". It is named after what the core says it does at that moment, never after what should come next.
8. The one greeting stands on the first screen: "Hi Captain, where do you want to go today?" with the name you gave, and "Hi, where do you want to go today?" without one.
9. Landings: G first, then ft/min. Soft, good, firm, hard by the aircraft type. These four are the name of a class, not praise. The one place for praise is the pair "Went well." and "To try." in Insights.

## How it is written

1. Sentence case, for titles, buttons and labels too. A word is not set in capitals to make it louder. Short forms of flying stay as they are: STD, QNH, QFE, IAS, ATC, FL250. So do days and months, wayPoint's own places, "in Settings", and the name of a button a sentence speaks of, "Press Dispatch"; one of another's page as it is written there, "File Plan".
2. One typeface for everything, B612, for codes and figures as well. Weight and size make the difference.
3. No exclamation marks, no emoji, no long dashes.
4. Units stand after the figure, with a space: 104 NM, 5,900 kg, 420 kt. A frequency has no unit: 126.700. A flight level has no space: FL250. The level says STD, QNH or QFE.
5. Times are UTC, hours and minutes, with Z after the figure; a sentence says UTC. A local time says "local".
6. Examples use invented data only: XAMPLE1, Example Air, XEXA to XEXF, XX-AAA, XTWN.

## How sure it is

1. A value of the plan carries the tag "plan".
2. An estimate says "about". What is probable and not told by anyone says "likely".
3. An old reading keeps its last figure, muted.
4. Nothing is guessed, and a missing thing is never told as a fact: "No ATC online" only after a fresh answer, else "No connection to {network}".

## What can't be read

A value that can't be read is not shown, or has its short sign. It never has a figure, and never only "can't tell". No paragraph explains an empty place.

| What | Then |
|---|---|
| A value nothing depends on: Mach, wind, vertical speed, passengers | Not shown. Its place closes. |
| Fuel | "no reading" beside "Fuel", muted |
| Altimeter setting, also one that does not follow the aircraft | "not read" beside the level, muted, never amber |
| ATC that is not read | "No connection to {network}" where the frequency stands. The line ahead claims nothing about ATC. The reason is one press away. |
| Network state | "{network}?" beside the callsign, neither online nor offline |
| Squawk, while it is checked | "Squawk: ask ATC" |
| A live value where the plan has one | The plan's value with the tag "plan" |
| No sim | "Sim not connected." The line stays, the aircraft is dim, no live value, no sky |
| No weather report | "No report", and no weather picture. An old report stands with its age. |
| No place or no time for the sky | The flat ground tone. Never a guessed light. |
| Where an action stands | "at work" with its time, and no small step is marked done |

## Names of products

1. A sentence never has a product's name written into it. It has the job in its place, "Signed out of {airline}.", and `src/web/src/wire/names.ts` fills in the name the catalogue gives. The jobs are airline, planner, network, client, tracker, handling, loading, weather and realFlights.
2. Until the catalogue is there, and for a job nobody has, the plain word stands: "your airline's site", "the planner", "the network", "the network's client", "the tracker". Never an empty place or an id.
3. The names in this guide are examples of what the pilot reads.

## Tips

Tips and the line that says what a place is for stand behind "Show tips" in Settings, which is on by default. A page must be clear without them. What the pilot has to know is never only in a tip.

## The copy inventory

Every sentence and label of the pages stands in `copy/`, one file for each stage and each page, so that all words of a screen can be read in one go:

- `copy/stage/<stage>.json` for a stage of the flight, by the name the code has for it: `cruise.json`, `taxiOut.json`.
- `copy/pages/<page>.json` for a page, by its file or folder under `src/web/src/pages`, with a small first letter: `flows.json`.
- `shared.json` in either folder for what stands on more than one of them whatever they show, such as the online state.
- `copy/app/<source>.json` for a source that stands directly in `src/web/src` and gives its sentences to several pages: `brief.json`. These files are written by a run, which keeps the names you gave to what is filled in: `UPDATE_COPY=1 node --test src/wire/lineWords.test.ts` in `src/web`. Read the difference before you commit it.

A file is a list, one entry on a line. A change of the page adds its sentences to its own file, so two changes side by side don't meet. The entry is the sentence as the code has it. What is filled in stands in curly brackets under a name of your choice: "Landing in {minutes} min". The jobs above keep their own names.

An entry with more to say is an object:

| Field | What it holds |
|---|---|
| `says` | The sentence |
| `reads` | How it reads with the plugins that ship with wayPoint. Needed when a job stands in it. |
| `from` | The file under `src/web/src` that says it, when that is one of the maps (`wire/activities.ts` for the name of a step, `wire/values/` for a short sign) or a source beside the pages |
| `names` | A list of what this one sentence writes in capitals as a name or a short form the test doesn't know: `["World Map"]` |
| `why` | The reason for the wording, where a reviewer would ask |

A component of `src/web/src/ui` has no words of its own: the page gives them, labels for a screen reader too. The gallery's scenes are samples and stay outside the inventory.

The test fails on a sentence that is not in the inventory, and on an entry nobody says any more. It holds both for the stages, the pages and the sources beside them, and tries itself on a planted one of each kind.
