// The cards over the cockpit: once a second wayPoint is asked which ones are to be on the screen now. New ones are shown, the others are
// taken away. Showing a card and taking it away are the only two calls to the sim. No word of a card goes into the console.

/** Every look wayPoint may name: its icon, from design-system/line/icons, and its colour. Another word than these is drawn as `test`, plain. */
export const LOOKS = {
  atcMessage: ['headset', 'blue'],
  pilotMessage: ['user', 'grey'],
  atcAhead: ['radio-tower', 'blue'],
  atcOnline: ['tower', 'blue'],
  offNetwork: ['plug', 'red'],
  connected: ['plug', 'green'],
  wrongAltimeter: ['gauge', 'red'],
  countdown: ['timer', 'grey'],
  needsYou: ['needs-you', 'grey'],
  away: ['coffee', 'grey'],
  topOfDescent: ['stage-descent', 'grey'],
  arrivalChanged: ['runway', 'grey'],
  flightDone: ['stage-debrief', 'green'],
  landing: ['landing', 'green'],
  standReady: ['passengers', 'green'],
  test: ['bell', 'grey'],
};
/** The ink of the line at the edge and of the icon, and the ground. */
export const TONES = {
  blue: ['#8ccbff', '11,13,16'],
  green: ['#7fd99a', '11,13,16'],
  grey: ['#a3acb8', '11,13,16'],
  red: ['#ff9385', '58,16,13'],
};

/** Every id the app ever uses. None comes from wayPoint. */
export const IDS = ['WP1', 'WP2', 'WP3', 'WP4', 'WP5', 'WP6'];
const MOST = 3, LOST = 3, TITLE = 60, TEXT = 200, LONGEST = 20000;

/**
 * The sim turns a card's text into markup. So whatever comes from outside is written as the numbers of its characters: only A to Z, digits
 * and spaces stay, and never the first one, which could begin a word the sim looks up.
 */
export function harmless(text, most) {
  // Marks nobody sees, and those that turn the direction of writing, could make a text read as another one.
  const plain = text.slice(0, LONGEST).replace(/[\u061c\u200b-\u200f\u202a-\u202e\u2060-\u2069\ufeff]/g, '').replace(/[\u0000-\u001f\u007f-\u009f\u2028\u2029]+/g, ' ').trim();
  // Whole characters. Half of one is left out.
  return Array.from(plain).filter((c) => c.length > 1 || !/[\ud800-\udfff]/.test(c)).slice(0, most)
    .map((c, i) => (i > 0 && /[A-Za-z0-9 ]/.test(c) ? c : `&#${c.codePointAt(0)};`)).join('');
}

/** Sizes on a screen 1080 high. */
const h = (px) => `${(px / 10.8).toFixed(3)}vh`;

/**
 * The whole card is this one drawing, in the card's heading; the sim's own parts of the card are hidden by its id. Each odd part was seen
 * to be needed in the sim: a style element is printed as text unless it is hidden itself, two blocks stand beside each other unless told
 * to be a column, and an svg element stays empty where a picture of it is drawn.
 */
export function drawn(id, look, title, text, icons) {
  const [ink, ground] = TONES[LOOKS[look][1]], me = `[notifid="${id}"]`;
  const css = `${me}{width:${h(400)}!important;padding:0!important;background:none!important}`
    + `${me} [name="BackgroundBlock"],${me} [name="Content"],${me} [name="Debug"]{display:none!important}`
    + `${me} [name="Header"]{display:block!important;padding:0!important;width:100%!important}`;
  const row = `display:flex;flex-direction:row;align-items:center;box-sizing:border-box;width:${h(400)};padding:${h(8)} ${h(14)} ${h(8)} ${h(12)};background-color:rgba(${ground},0.68);border-left:${h(3)} solid ${ink};border-radius:${h(4)};color:#f1f4f8;line-height:1.3`;
  const icon = `display:block;flex:none;width:${h(24)};height:${h(24)};margin-right:${h(12)};background-image:url(data:image/svg+xml;base64,${icons[look]});background-size:100% 100%;background-repeat:no-repeat`;
  const line = (px, weight, colour, words) => `<div style="display:block;width:100%;text-align:left;word-wrap:break-word;font-size:${h(px)};font-weight:${weight};color:${colour}">${words}</div>`;
  return `<div style="display:block"><style style="display:none!important">${css}</style><div style="${row}"><div style="${icon}"></div>`
    + `<div style="display:flex;flex-direction:column;align-items:flex-start;flex:1 1 auto;min-width:0">${line(16, 700, '#f1f4f8', harmless(title, TITLE))}${line(14, 400, '#d3dae2', harmless(text, TEXT))}</div></div></div>`;
}

/** The cards of an answer, or null for anything that is not one. Only these four parts of a card are ever looked at. */
export function cardsOf(answer) {
  if (typeof answer !== 'string' || answer.length > LONGEST) return null;
  let said;
  try { said = JSON.parse(answer); } catch (e) { return null; }
  if (!said || said.v !== 1 || !Array.isArray(said.cards) || said.cards.length > MOST) return null;
  const right = (c) => !!c && Number.isSafeInteger(c.id) && typeof c.look === 'string' && typeof c.title === 'string' && typeof c.text === 'string';
  if (!said.cards.every(right) || new Set(said.cards.map((c) => c.id)).size !== said.cards.length) return null;
  return said.cards.map(({ id, look, title, text }) => ({ id, look: Object.prototype.hasOwnProperty.call(LOOKS, look) ? look : 'test', title, text }));
}

export class Cards {
  // waypoint: the one address that is asked. icons: a picture for each look. fetch, every(run, ms) and end(timer): the browser's. listener() gives the
  // sim's way to its cards, params() an empty one of the sim's own class for what a card holds. Either may be missing or fail.
  constructor({ waypoint, icons, fetch, every, end, listener, params }) {
    Object.assign(this, { address: `${waypoint}/tablet/cards?v=1`, icons, fetch, every, end, listener, params });
    this.timer = null;
    this.sim = null;
    // What is on the screen: the id, and the card that stands there.
    this.up = new Map();
    this.last = -1;
    this.asked = 0;
    this.read = 0;
    this.hanging = 0;
  }

  /** From the start of the flight, with the tablet closed too. */
  start() {
    if (this.timer !== null) return;
    this.silent = 0;
    this.cleared = false;
    this.timer = this.every(() => this.ask(), 1000);
    this.ask();
  }

  stop() {
    if (this.timer === null) return;
    this.end(this.timer);
    this.timer = null;
    this.takeAll();
  }

  ask() {
    this.clear();
    if (this.silent >= LOST) this.takeAll();
    this.silent++;
    // Each question tells wayPoint that a card can be shown. Where the sim has no way to show one, none is asked, no card is left, and Windows takes over.
    if (!this.able()) { this.takeAll(); return; }
    const number = ++this.asked, { timer } = this;
    // The browser keeps few connections to one address, and the page's frame needs them too: while three hang, none
    // is asked. One can't be ended from here, so its place is free only when it is answered or fails, as it does when wayPoint wakes or closes.
    if (this.hanging >= LOST) return;
    this.hanging++;
    const done = (answer) => {
      this.hanging--;
      if (this.timer !== timer) return;
      const cards = cardsOf(answer);
      // A late answer to an older question says nothing about now.
      if (cards && number > this.read) {
        this.read = number;
        this.silent = 0;
        this.bring(cards);
      } else if (number === this.asked && this.silent >= LOST) this.takeAll();
    };
    this.fetch(this.address).then((r) => (r.ok ? r.text() : null)).then(done, () => done(null));
  }

  /** Whether the sim still has what a card needs. Looked at each second: an update of the sim can take it away, and a page still loading brings it later. */
  able() {
    try { return !!this.sim && !!this.params(); } catch (e) { return false; }
  }

  /** The cards of a page before this one can't stay for ever: once at the start, all six ids are taken away. */
  clear() {
    if (this.cleared) return;
    if (!this.sim) try { this.sim = this.listener() || null; } catch (e) { return; }
    if (!this.sim) return;
    IDS.forEach((id) => this.hide(id));
    this.cleared = true;
  }

  bring(cards) {
    const same = (a, b) => a.id === b.id && a.look === b.look && a.title === b.title && a.text === b.text;
    for (const [id, card] of Array.from(this.up)) if (!cards.some((c) => same(c, card))) this.take(id);
    for (const card of cards) if (!Array.from(this.up.values()).some((c) => same(c, card))) this.show(card);
  }

  show(card) {
    // The next free id in the round, so the one just taken away rests the longest.
    const at = IDS.map((_, i) => (this.last + 1 + i) % IDS.length).find((i) => !this.up.has(IDS[i]));
    if (!this.sim || at === undefined) return;
    const id = IDS[at];
    let params;
    try { params = this.params(); } catch (e) { return; }
    params.title = ' ';
    params.description = ' ';
    params.contentData = JSON.stringify({ header: drawn(id, card.look, card.title, card.text, this.icons) });
    params.style = 'ASSISTANCE';
    this.last = at;
    // Before the call: one that fails half way is taken away again all the same.
    this.up.set(id, card);
    try {
      this.sim.triggerToAllSubscribers('SendNewNotification', {
        __Type: 'NotificationData', id, type: 'STACKABLE', theme: 'GAMEPLAY', style: 'ASSISTANCE', title: '', description: '',
        image: '', buttons: [], params, hasGauge: false, priority: 0, sound: '', deletable: true,
      });
    } catch (e) { /* the sim says nothing about a card either way */ }
  }

  takeAll() { for (const id of Array.from(this.up.keys())) this.take(id); }

  /** One that could not be taken away is tried again with the next question. */
  take(id) { if (this.hide(id)) this.up.delete(id); }

  // These three values and nothing more: with a fourth the sim drops the call, and the card stays for ever.
  hide(id) {
    try { this.sim.triggerToAllSubscribers('HideNotification', 'STACKABLE', 'GAMEPLAY', id); } catch (e) { return false; }
    return true;
  }
}
