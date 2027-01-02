# Wording

How wayPoint speaks: on the PC, the phone and the tablet, in notifications and aloud. It holds for every text a pilot reads. The tests read the tables of this page, so a change here changes the rule.

## 1. The rule

**Every word tells the pilot something new, exact and useful now. Otherwise it goes.**

Three questions, in this order, for each text on a screen:

1. **Is it already on this screen?** As a word, a figure, a sign or a place on the line. Then it goes. (once)
2. **Would the pilot know or do anything different without it?** If not, it goes. (needed)
3. **Can it be read in two ways, or sound like a fault of the app?** Then say who or what, and what is so. (clear)

Where a fact stands. If it fits two places, the higher one keeps it.

| Place | It says | It never says |
|---|---|---|
| Large word and figures on top | the phase and the values of now | what is being done |
| The sentence | what is going on, or what the pilot must do | a figure or a state that stands elsewhere |
| The line | where the flight is, what is behind and ahead | a value that stands on top |
| Rows under a stop | the parts, with a sign for each state | the state in words, unless no sign can tell it |
| An opened value | what explains it: from the plan, an estimate, old, a warning | what its name says already |

A phase has one sentence. Of several, the most urgent is said: a fault, your turn, a caution, what is at work, then a plain fact. With nothing to say there is none.

**Four exceptions.** The sentence may name one of the rows ("vPilot is starting." above the row "vPilot"). A report that is read as a whole, such as an airport's weather, keeps its values. A warning, and what a press will do, may be said again where the pilot acts. Read aloud, every sign has its words.

## 2. Voice and tone

wayPoint speaks like a dispatcher beside the pilot: it does the work around the flight, says what is so, and says plainly what it did not do. It is calm, exact and short. It does not greet, praise, joke, beg or excuse itself: no "Welcome", "Great", "please", "sorry", "Oops". It never guesses and never blames. Words of flying are used as pilots use them; wayPoint makes no words of its own.

Two things are fixed. The one greeting stands on the first screen: "Hi Captain, where do you want to go today?" with the name the pilot gave, "Hi, where do you want to go today?" without one. Of a landing the G comes first, then ft/min. Soft, good, firm and hard name its class; the one place for praise is the pair "Went well." and "To try." in Insights.

| Moment | The pilot | wayPoint | Example |
|---|---|---|---|
| At the gate | has time, wants to see what is done and what is theirs | says each step once: what is at work, whose turn it is | "SimBrief generates the plan." |
| Busy in the air | reads at a glance | shows values and says only what needs an act; from lining up to 10,000 ft, from 10,000 ft on the way down until the runway is left, and for 5 minutes after a rejected take-off or a go-around, it holds back what can wait and tells the newest of each kind afterwards, and of other pilots' messages the newest of each pilot with its time. What can't wait comes at once: a controller's message, the top of descent, a wrong altimeter setting, a call back from a time away, a sign-in or a security check. Another runway or QNH at the destination on the way down comes at once too, on the page alone | "Top of descent in 2 min. Come back." |
| Emergency | has no hand free | shows the nearest airport with what is known of it, and nothing that asks, counts or acts; a controller who calls is told at once, the rest after it, then for 5 minutes only what can't wait. It calls no airport suitable and says how old a wind is | "Nothing is sent, closed or disconnected." |
| Something wrong | wants to know what failed, what still holds, what to do | says these three, in this order, and nothing else | "Pegasus didn't start. Without Pegasus, no report will be sent." |
| Done | wants the result | gives the value, never "Done" | "Report sent through Pegasus. Landing 180 ft/min, air time 1 h 05 min." |

The levels of an alert are those of the flight deck. Colour is never the only sign.

| Level | Means | How it shows | Today |
|---|---|---|---|
| Warning | notice now, act now | amber with its sign on the page, and a notification; the card in the sim is red. The page keeps it until the cause is gone; the card of a lost connection goes after 60 s | wrong altimeter setting, off VATSIM in flight |
| Caution | notice now, act later | amber with its sign, in the sentence; it stays until the cause is gone | severe turbulence ahead, the filed level differs from the plan |
| Advisory | notice, perhaps act | a plain sentence or a quiet notification that goes by itself | ATC ahead, top of descent, ready at the stand |
| Silence | all is as planned | nothing | no "all good", no "nothing to do" |

"Your turn" and the fault of a step are no alert levels: they are an ask and a fault, each with its pattern below.

## 3. A pattern for every kind of text

Find the kind, then write to its pattern. "Good" and "Not" are texts of wayPoint.

- **Button** `button`: `{verb} {object}`. A step of an action is named the same way: "Read the plan". It is named after what is done at that moment, never after what comes next.
  - Must: the verb of section 4; what the press does. It may be the pilot's own words: "I've booked it". Never "OK" or "Yes", but for the question about the air (see Question). A dangerous answer is never the filled button.
  - Good: "Open Pegasus" · "Book it for me" · "Look for the booking" **Not:** "Stop the countdown" (names a step inside the app; "Stop" says it)
- **After a press** `pressed`: `{result in one word}. {what happens next}.`
  - Must: the verb of the button; the value or the reference where there is one; what wayPoint will not do again where a press must not be made twice.
  - Good: "Sent. wayPoint checks that it is filed." **Not:** "wayPoint pressed Send and waits for VATSIM to show your flight plan. Nothing to press."
- **Waiting** `waiting`: `Waiting for {what}.` then `Then {what follows}.` or `If none comes, {what to do, or that wayPoint says so}.`
  - Must: the thing waited for, by its name; how long when that is known; the step for the case that it does not come. Never "Loading", "Processing", three dots.
  - Good: "Waiting for SimBrief's plan. If none comes, wayPoint says so here." · "It can wait until wayPoint has finished your flight." **Not:** "wayPoint may have pressed Generate Flight."
- **Success** `success`: `{thing} {its new state or value}.` then `{what is left to do}.`
  - Must: the value in place of "Done". No praise, no "successfully". Nothing at all where a tick or a value shows it.
  - Good: "Back on VATSIM, plan attached." **Not:** "Done" as the state of a step that has a value
- **Question** `question`: `{question}?` with its answers as buttons, each a verb or the thing itself.
  - Must: asked only when the answer changes what wayPoint does. It names its object. Never "Yes" and "No", but for one: a question about what the pilot is doing in the air. It is answered in one glance, so its answers are "Yes" and "No".
  - Good: "Jumpseat to which airport?" · "Is this your booking's plan?" with "Use this plan" · "Going back to XEXA?" with "Yes" and "No" · "Going to another airport?" with "where?", up to three codes and "No" **Not:** the answers "Yes, fly it" and "No, it is not"
- **Before something that can't be taken back** `confirm`: title `{verb} {object}?`, then what is lost, what stays, and the buttons `{verb} {object}` and `Keep {object}`.
  - Must: what is lost, and that it can't be taken back; what wayPoint leaves alone elsewhere. The verb of the title is the verb of the button and of the text. The safe button is the filled one, and it is never "Cancel".
  - Good: "Cancel this flight?" "wayPoint discards this flight and what it recorded." with "Cancel this flight" and "Keep the flight" **Not:** "wayPoint deletes everything it keeps on this PC" under the button "Erase everything"
- **Caution** `caution`: `{condition}{, where or when}.` then `{what to do}.`
  - Must: the value and its place or time. Where two sources differ: both values, and no winner.
  - Good: "Filed FL240. The plan says FL250." · "Severe turbulence near XAAAC in about 5 min." **Not:** "Check the flight plan" (what is wrong with it is not said)
- **Warning** `warning`: `{condition}.` then `{the act, with its value}.`
  - Must: the act as an order. The same words on the page, in the notification and aloud. Never for something normal.
  - Good: "Wrong altimeter setting" with "Set QNH 1013. You are below the transition level." **Not:** "Altimeter, wrong now" (no act)
- **Fault** `fault`: `{what failed}.` then `{what was not done, or what still holds}.` then `{what to do}.`
  - Must: one text for each cause. The step to take; where a button beside the sentence names it, the sentence leaves it out. No code, no "error", no cause that is only guessed.
  - Good: "vPilot didn't start. It asks for administrator rights, which wayPoint never gives. Start it yourself." **Not:** "wayPoint can't read the flight file." (no step, and "not read" is the word)
- **Not certain whether it worked** `unsure`: `{thing} may already be {booked, filed, sent}.` then `Look in {where} before you {act}.`
  - Must: the outcome that is not known, never a press of wayPoint as a guess; where to look; that wayPoint does not press again.
  - Good: "Your report may already be sent. Look in Pegasus before you press anything." **Not:** "wayPoint may have pressed Complete Flight."
- **A value that is not read** `novalue`: its term in the value's place: `no reading`, `not read`, `not known`, `not recorded`, or the plan's value with the tag `plan`.
  - Must: never a figure, never a guess, no paragraph. The reason is one press away. Section 6 has the list.
  - Good: "Fuel, no reading" **Not:** "No data" · "Can't tell"
- **Empty** `empty`: `No {thing}{ yet}.` then `{the one next step}.`
  - Must: empty is kept apart from not read. An empty sky is no fault. No comfort.
  - Good: "No ATC online" · "No flight with an ATC record yet." **Not:** "Nothing here yet, and that is fine. Your first debrief will be full on day one."
- **Setting with its help** `setting`: label `{thing}`; help `On: {what wayPoint does}. Off: {what you do}.`
  - Must: help only where the pilot would not know what to type, would read a state wrongly, or can't foresee what a switch does elsewhere. A privacy or own-risk note stands word for word.
  - Good: "On: when you press Dispatch, wayPoint files your plan on VATSIM. Off: wayPoint does not file, and you file on VATSIM yourself." **Not:** "Each after a countdown you can stop."
- **Notification** `notification`: title `{what happened, or what to do}`; body `{the value, or the one step}`; one button `{verb} {object}`; before wayPoint acts by itself two, "Stop" and "Open wayPoint".
  - Must: it stands alone and says nothing twice. No name of the app in the title: Windows shows it. Nothing private. It goes when its cause goes.
  - Good: "Top of descent in about 5 min" with "By your plan, about 10:39Z." · "Refresh Pegasus" with "Your booking is ready." **Not:** "wayPoint needs you" with "Refresh Pegasus, your booking is ready. In Pegasus press refresh, so your booking shows."
- **Label and heading** `label`: `{noun}`.
  - Must: the term of section 5. A time is named by its kind: Off blocks, Take-off, Landing, On blocks.
  - Good: "Off blocks" **Not:** "Departure" over a time
- **Spoken** `spoken`: `{what it is}, {its state or value}`; a button that stands more than once: `{label}: {its object}`.
  - Must: every sign has its words. Short forms are spoken as pilots say them. No "button", no "icon".
  - Good: "Check again: Where" · "Altimeter, not read now" **Not:** two buttons "Stop" on one screen that sound the same

The limits, as the tests read them. "Sentences 0" means no full stop. Words are counted up to a full stop, a question mark or a colon, and what is filled in is one word. The table gives each kind's limit; 14 only where a text must say what wayPoint will not do, give a privacy or own-risk note, or tell how a figure is measured. The tests hold the limits of a button and of a notification's title and body, and for every text 14 words and no three dots. The reviewer holds the rest.

| Kind | Sentences | Words in a sentence | Characters |
|---|---|---|---|
| `button` | 0 | 4 | 24 |
| `pressed` | 2 | 10 | |
| `waiting` | 2 | 10 | |
| `success` | 2 | 10 | |
| `question` | 1 | 10 | |
| `confirm` | 3 | 14 | |
| `caution` | 2 | 12 | |
| `warning` | 2 | 10 | |
| `fault` | 3 | 14 | |
| `unsure` | 2 | 14 | |
| `novalue` | 0 | 3 | |
| `empty` | 2 | 10 | |
| `setting` | 2 | 14 | |
| `notification title` | 0 | 8 | 40 |
| `notification body` | 2 | 12 | 90 |
| `label` | 0 | 3 | 24 |
| `spoken` | 1 | 10 | |

## 4. Actions

One verb for one act: on the button, while it runs and in the result. The result is the value where there is one.

| Act | Button | While it runs | Result |
|---|---|---|---|
| Begin the evening | Dispatch | the step at work | the phase |
| Book | Book it for me | Booking your flight | Booked |
| Generate the plan | Generate it in SimBrief | Generating your plan | Plan read, made 10:00Z |
| File the plan | File it myself | Filing your flight plan | Filed FL250 |
| Start apps | Start the rest · Start it again | vPilot is starting. | Running |
| Connect | Connect now | Connecting as XAMPLE1 | Connected as XAMPLE1 |
| Disconnect | Disconnect now; beside a question of something else: Disconnect vPilot now | Disconnecting XAMPLE1 | Off VATSIM since 10:21Z |
| Step away | Step away | Leaving VATSIM. | You are away. |
| Look at the whole flight, for 20 s | Leg · Phase | | |
| Come back | I'm back | Going back to VATSIM | Back on VATSIM |
| Send the report | Send it | Sending your report in Pegasus | Report sent |
| Answer how a flight ended that did not go as planned. Each reason is one sentence: "You landed at XEXC, not at XEXB. Send the report?" | Send it in Pegasus · No report · End this flight · Later | Waiting for your Submit in Pegasus. | Sent |
| Refresh: the tracker's list only | none, or "press refresh in Pegasus" | wayPoint refreshes Pegasus | the booking shows |
| Check again: a source is read anew | Check again; where its name is needed: Check vAMSYS again | Reading your flights | Read 10:00Z |
| Try again: only the act named above it, once more | Try again | as the act | as the act |
| Look for the booking: wayPoint looks by itself, and books nothing | Look for the booking; Check again while the site has a fault | Looking for your booking | what it found |
| Look at {site}: its page opens for you | Look at vAMSYS | | the page |
| Sign in · Sign out | Sign in to vAMSYS | Checking the sign-in | Signed out of vAMSYS. |
| Choose | Choose | | the chosen value |
| Save | Save | Saving | Saved |
| Remove: out of wayPoint, can be added again | Remove | | Removed |
| Forget: what wayPoint knows of an app | Forget it · Keep it | | |
| Delete: a file of yours, for good | Delete | | Deleted |
| Erase: all that wayPoint keeps | Erase everything · Keep everything | | first start |
| Cancel: a flight in wayPoint, never a booking | Cancel this flight · Keep the flight | | |
| End the flight | End this flight · Keep the flight | | kept as incomplete |
| Stop for tonight: a flight at the gate, never a booking | Stop for tonight | | Stopped for tonight. |
| Close the apps, which also disconnects | Close the apps · Keep them open | Closing your apps. | |
| Exit: wayPoint ends, and its icon in the tray goes | Exit wayPoint · Keep wayPoint open | | |
| Skip | Skip booking · Skip the plan · Skip filing | | Skipped |
| Stop: a count before wayPoint acts. It begins with what happens | Stop | wayPoint disconnects you from VATSIM in 10 s. Press Stop to stay online. | Stopped. Connect in vPilot. |
| Say that it is done | Done · I've booked it · I've generated it | | |
| Say what became of a silent MSFS | Keep waiting · It crashed | | |

"Submit", "Create Booking", "Generate Flight", "Start Flight" and "Send to VATSIM" are buttons of other products. They are written as they stand there and are never a verb of wayPoint.

## 5. One word for one thing

A new word is added here first, then used everywhere. The tests hold this first table: no text has a phrase of "Never", but those the test names with their reason. A phrase with a capital is a button and is looked for as it is written.

| Say | Never | When |
|---|---|---|
| No ATC online | can't see ATC, no ATC seen online, nobody is online | nobody is there |
| Off VATSIM | VATSIM lost, connection lost, connection to VATSIM lost | the pilot's connection ended |
| No connection to VATSIM | can't be read, could not be read, can't be reached | the network does not answer |
| no reading | unavailable, no data | the sim or the ground handling gives no value |
| not known | unclear | it can't be worked out |
| Not known: {why} | can't tell | a value; in a sentence "wayPoint doesn't know if". Better than both: the reason and what to do, "The flight list was not read. Look in vAMSYS." |
| about | approx, est. | wayPoint worked it out |
| likely | probably, maybe | a station that may be the one to call |
| may already be | may have pressed, may have booked | an outcome elsewhere that is not known |
| Waiting for | and waits for, nothing to press, nothing for you now | a wait |
| Stop | countdown | ends a count before wayPoint acts |
| press | click, tap, press in | a button, on every device |
| choose | pick, picks, picked | one of a list |
| generate | make the plan, makes the plan, made the plan | the planner and its plan |
| app | tool, tools | what the pilot runs to fly |
| key | token | what a service gives for access |
| didn't answer | did not answer, has not answered, answer in time | asked once, no reply |
| switch on, switch off | turn on, turn off, turn them on | a setting |
| your flights file | flight file | the file of all flights |
| Try again | retry | repeat an act that did not work |
| Check again | Read again | the button for a source read anew. "Was read again" stays: it says what wayPoint did |
| Your turn | needs you | the pilot must act |
| once you say it is booked | press I've booked it, then I've booked it, press it again, come back and press | the pilot was in another product: the button beside it is their own word |
| the time, or nothing | in a moment | when something comes is not known |
| wayPoint books nothing | only looks for the booking | beside the button "Look for the booking" |
| Forecast | expected: | what a forecast says |
| way back | the way you came, return flight, round trip | the flight to where the last one came from. Never "return" for it either |
| phase | stage, stages | a part of a flight, such as the climb. Never "leg" either: a leg is a flight from one airport to the next |

These depend on the meaning, so the reviewer holds them.

| Say | Never | When |
|---|---|---|
| company time | as soon as possible | Off blocks of an airline's flight for which nobody chose a time: the booking keeps the one the airline's form fills in |
| scheduled | the airline's time | the hour the airline's list has for a flight |
| not read | error, failed | a source did not answer |
| take-off rejected | aborted, failed, RTO | a take-off roll that ended on the runway: a fact with its time, never told as a fault |
| turned back | returned, went back | a flight that goes back to its departure: the stop on the line with its time, and how the flight ended |
| emergency | mayday, distress | the pilot said it or the network showed squawk 7700: a fact with its times, in no score |
| not recorded | missing | it is past and was not kept |
| plan (tag) | planned value, expected | the value comes from the plan |
| wayPoint doesn't know if | can't see whether | a sentence about what is not known; "Not known if" where room is short |
| Launch | Start | the stop where the apps start |
| Dispatch | Start | the press that begins an evening |
| Off blocks, On blocks | departure, arrival (as a time) | the times at the stand |
| plan | flight plan | what the planner generates |
| flight plan | filing, plan | what the network holds |
| MSFS | the sim | the program: it starts, loads, closes |
| the sim | MSFS | where the aircraft is: readings, pause, position |
| ground handling | handling | the job; its name where the catalogue has one |
| stand | gate, parking | the general word for where the aircraft parks. A place whose name the sim gives is called by that name, "Gate B12" or "Stand 214", and "Parked" when it is not read. It stands under or over its stop on the line, never in the sentence. A gate alone is a height on the approach |
| type | enter | letters and figures into a field; a PIN is entered |
| paste | enter | what wayPoint copied for another product |
| look in, correct, set | check | the pilot's own step |
| made 08:00Z | from 08:00Z | when a plan was generated |
| not working | failed | a plugin that does not do its job |
| didn't start | failed, crashed | an app |
| isn't answering | not responding | wayPoint itself, or a source asked again and again |
| is running | runs | the state of an app |
| by itself · yourself | automatically, for you · manually, by hand | who acts |
| can't be taken back | can't be undone, permanent | no undo |
| air time, block time | flight time | take-off to landing, off blocks to on blocks |

## 6. How it is written

1. Sentence case, for titles, buttons and labels too. No word is set in capitals to make it louder. Short forms of flying stay: STD, QNH, QFE, IAS, ATC, FL250. So do days and months, wayPoint's own places ("in Settings") and a button a sentence speaks of ("Press Dispatch"); one of another product as it is written there ("File Plan").
2. A sentence ends with a full stop. A button, a label, a heading, a value and the title of a notification have none. A colon stands before what explains: "Off: you file on VATSIM yourself." No exclamation marks, no emoji, no long dashes, no three dots. A question mark stands only on a question the pilot answers or asks.
3. Short negatives: can't, doesn't, didn't, isn't. Written out where "not" is the message: "wayPoint did not file", "does not press again".
4. Figures are digits, with a comma in thousands: 5,900 kg. Units stand after the figure, with a space: 104 NM, 420 kt, 1,000 ft, 180 ft/min. A frequency has no unit: 126.700. A flight level has no space: FL250. The level says STD, QNH or QFE. A difference is said in words: "1,700 ft above the planned descent".
5. Times are UTC, hours and minutes, with Z after the figure, in a sentence too: 10:39Z. A local time says "local". A date is day and short month, the time after a comma: 28 Sep, 10:00Z. A duration: 8 s, 42 min, 1 h 05 min. An age: "2 h ago", "read 10:00Z".
6. A value of the plan carries the tag "plan". An estimate says "about". What is probable and not told by anyone says "likely". An old reading keeps its last figure, muted.
7. Nothing is guessed, and a missing thing is never told as a fact: "No ATC online" only after a fresh answer, else "No connection to {network}".
8. A sentence never has a product's name written into it. It has the job in its place, "Signed out of {airline}.", and `src/web/src/wire/names.ts` fills in the name the catalogue gives. The jobs are airline, planner, network, client, tracker, handling, loading, weather and realFlights. For a job nobody has, the plain word stands: "your airline's site", "the planner", "the network", "the network's client", "the tracker". Never an empty place or an id. The names in this page are examples of what the pilot reads.
9. Examples use invented data only: XAMPLE1, Example Air, XEXA to XEXF, XX-AAA, XTWN.
10. Tips, and the line that says what a place is for, stand behind "Show tips" in Settings. A page must be clear without them. What the pilot has to know is never only in a tip.

**What can't be read.** A value that can't be read is not shown, or has its short sign. It never has a figure.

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
| No weather report | "No report", and no weather picture. An old report stands with a small clock and its time. |
| No place or no time for the sky | The flat ground tone. Never a guessed light. |
| Where an action stands | "at work" with its time, and no small step is marked done |

## 7. Who acts

| Subject | When | Example |
|---|---|---|
| wayPoint | it did, does or will not do something in another product | "wayPoint pressed Create Booking once and does not press again." |
| The other product | it acts, asks or does not answer | "vAMSYS asks for a security check." |
| You | the pilot must act, or chose | "You chose to stay off." · "Start it yourself." |
| Nobody | a state, a wait, a value | "Boarding." · "MSFS is loading." |

Say what is so, not what wayPoint does: "Boarding.", not "wayPoint is reading the boarding". wayPoint never says "I" or "we"; a button may be the pilot's own words. "Press" is said only when the pilot has to press, with the name of the button.

## 8. A new text, and its review

For the writer:

1. Is it on this screen already, as a word, a figure, a sign or a place? Then write nothing.
2. Would the pilot know or do anything different with it? If not, write nothing.
3. Which kind is it? Write to its pattern in section 3, within its limits.
4. Name every thing by section 5 and every act by section 4. Who acts, by section 7.
5. Is it true for every state it can stand in? Look at the code around it.
6. A button says what its press does; no sentence explains a button.
7. Read the whole screen aloud, top to bottom.

For the reviewer, on each changed screen:

- Every text passes the three questions; what says nothing new is struck.
- Title, line and buttons read as one: an ask has at most two short sentences under its title, a third only for what wayPoint will not do; a fault and a text before something that can't be taken back may have their three. Nothing the title or a button says is said again. A text that only had words exchanged and still fails this list is rejected.
- Each text has its kind and keeps its parts and its limits.
- A fault, a wait and an uncertain result say what to do, or the button beside them does.
- What books, files, sends or closes still says what wayPoint did and will not do. No warning, privacy note or own-risk note has lost a fact.
- No new word for a thing that has one. The same verb on the button, while it runs and in the result.
- The screen is checked beside its scene in the gallery, on the phone's width too.

## 9. How it is kept

**The copy inventory.** Every sentence and label of the pages stands in `copy/`, one file for each stage and each page, so that all words of a screen can be read in one go:

- `copy/stage/<stage>.json` for a stage of the flight, by the name the code has for it: `cruise.json`, `taxiOut.json`.
- `copy/pages/<page>.json` for a page, by its file or folder under `src/web/src/pages`, with a small first letter: `flows.json`.
- `shared.json` in either folder for what stands on more than one of them whatever they show, such as the online state.
- `copy/app/<source>.json` for a source that stands directly in `src/web/src` and gives its sentences to several pages: `brief.json`. These files are written by a run, which keeps the names you gave to what is filled in: `UPDATE_COPY=1 node --test src/wire/lineWords.test.ts` in `src/web`. Read the difference before you commit it.

A file is a list, one entry on a line. A change of the page adds its sentences to its own file, so two changes side by side don't meet. The entry is the sentence as the code has it. What is filled in stands in curly brackets under a name of your choice: "Landing in {minutes} min". The jobs keep their own names. An entry with more to say is an object:

| Field | What it holds |
|---|---|
| `says` | The sentence |
| `reads` | How it reads with the plugins that ship with wayPoint. Needed when a job stands in it. |
| `from` | The file under `src/web/src` that says it, when that is one of the maps (`wire/activities.ts` for the name of a step, `wire/values/` for a short sign) or a source beside the pages |
| `names` | A list of what this one sentence writes in capitals as a name or a short form the test doesn't know: `["World Map"]` |
| `why` | The reason for the wording, where a reviewer would ask |

A component of `src/web/src/ui` has no words of its own: the page gives them, labels for a screen reader too. The gallery's scenes are samples and stay outside the inventory. Its scene `words` shows every kind of section 3 on its real component, with the good texts of this document; a new kind gets its view there first. The test fails on a sentence that is not in the inventory, and on an entry nobody says any more.

**The tests.** Each tries itself on a planted fault. What is still open stands in `src/web/src/testing/kept/` for the pages and in `tests/WayPoint.Tests/WordsKept/` for the rest, one file for each part. A list may only get shorter.

| Test | Holds |
|---|---|
| `src/web/src/wire/lineWords.test.ts` | the inventory; case, signs and filler; the table "What can't be read" |
| `src/web/src/words.test.ts` | the "Never" phrases of section 5 over every source of the pages and the tablet; 14 words, three dots, the limits of a button; that a "Good" text is one of wayPoint |
| `src/web/src/stage/onceAScreen.test.ts` | no figure, time, name or phrase twice on a drawn screen |
| `tests/WayPoint.Tests/WordsTests.cs` | the same phrases, 14 words and three dots for the core, the app and the plugins; the limits of a notification's title, body and buttons where they are written. One that is put together elsewhere, such as a controller's message, is the reviewer's |

**The script.** `node tools/words/inventory.mjs <folder>` lists every text of the sources by its kind, with its place, and marks what breaks a rule.

## 10. Taken from

| What is taken | From |
|---|---|
| Fewer words, the key word first, sentence case | Microsoft Writing Style Guide |
| A fault says what happened and a real fix; the title and length of a notification | Windows app writing style |
| Buttons name the result; no "Yes" and "No", but for the one question in the air; a wait says what for | Apple Human Interface Guidelines |
| One text for each cause; no "sorry", no "an error occurred"; after a send: what was done and what comes next | GOV.UK Design System |
| No "successfully"; a warning comes before the act; an empty place says why | Atlassian Design System |
| Delete destroys, Remove takes out, Cancel stops | Carbon Design System |
| Warning, caution, advisory; an alert goes when its cause goes | 14 CFR 25.1322 |
| Short affirmative alert texts; nothing raised in a busy phase | FAA human factors guidance |
| One word, one meaning; a verb only for its own act | ICAO phraseology guide |
| States and results are announced as a whole phrase | WCAG status messages |
