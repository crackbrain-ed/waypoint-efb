// What the app in the tablet and the panel of the toolbar share: one frame with wayPoint's own page, the question whether
// wayPoint runs, and the two words the page says to get and give back the keyboard. Nothing is sent into the frame.

// http://127.0.0.1:9317, put in by the build. No other address is asked or shown.
const WAYPOINT = __WAYPOINT__;
const PAGE = `${WAYPOINT}/tablet/`;
const HERE = `${WAYPOINT}/tablet/here`;

export const LINE = "wayPoint isn't running on this PC. Start it, and this page opens by itself.";

export class WayPointFrame {
  // room() and line() give the element the frame goes into and the one that holds LINE; hold() and release() are the two calls to the sim.
  constructor({ room, line, hold, release }) {
    this.room = room;
    this.line = line;
    this.hold = hold;
    this.release = release;
    this.frame = null;
    this.timer = null;
    this.silent = 0;
    this.typing = false;
    this.heard = (e) => this.hear(e);
  }

  start() {
    if (this.timer !== null) return;
    window.addEventListener('message', this.heard);
    this.askEvery(2000);
  }

  // Put away: nothing is asked, and nothing runs in a frame nobody sees.
  stop() {
    window.removeEventListener('message', this.heard);
    clearInterval(this.timer);
    this.timer = null;
    this.drop();
  }

  askEvery(ms) {
    clearInterval(this.timer);
    this.silent = 0;
    this.timer = setInterval(() => this.ask(), ms);
    if (!this.frame) this.ask();
  }

  // The answer can't be read from here, and need not be: that one came is enough. The third question in a row without one
  // takes the frame away. One that hangs counts as unanswered when the next is due.
  ask() {
    if (this.lost()) return;
    this.silent++;
    fetch(HERE, { mode: 'no-cors' }).then(() => {
      this.silent = 0;
      if (this.timer !== null && !this.frame) this.open();
    }, () => { this.lost(); });
  }

  lost() {
    if (!this.frame || this.silent < 3) return false;
    this.drop();
    this.askEvery(2000);
    return true;
  }

  open() {
    this.frame = document.createElement('iframe');
    this.frame.src = PAGE;
    this.room().appendChild(this.frame);
    this.line().style.display = 'none';
    this.askEvery(5000);
  }

  drop() {
    this.keys(false);
    if (!this.frame) return;
    this.frame.parentNode.removeChild(this.frame);
    this.frame = null;
    this.line().style.display = '';
  }

  // Two words, from this frame only. Another program on wayPoint's port gets no more than these. What the sim's browser
  // calls the sender is not known, and a word missed lets the letters typed reach the aircraft: so only a plain other web
  // address is refused. Then the frame has left wayPoint, and the keys are given back.
  hear(e) {
    if (!this.frame || e.source !== this.frame.contentWindow) return;
    if (/^https?:/i.test(e.origin) && e.origin !== WAYPOINT && e.origin !== `${WAYPOINT}/`) { this.keys(false); return; }
    if (e.data === 'field') this.keys(true);
    else if (e.data === 'nofield') this.keys(false);
  }

  // While a text field is open the sim keeps the letters from the aircraft.
  keys(held) {
    if (held === this.typing) return;
    this.typing = held;
    if (held) this.hold();
    else this.release();
  }
}
