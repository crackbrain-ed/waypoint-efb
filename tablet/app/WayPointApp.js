// wayPoint's small app in the tablet of MSFS 2024: an icon, one frame with wayPoint's own page, and one line when wayPoint
// isn't running. It reads and sets nothing in the sim, and sends nothing into the frame.
import { App, AppBootMode, AppSuspendMode, AppView, Efb } from '@efb/efb-api';
import { FSComponent } from '@microsoft/msfs-sdk';

const FILES = 'coui://html_ui/efb_ui/efb_apps/WayPointApp';
// http://127.0.0.1:9317, put in by the build. No other address is asked or shown.
const WAYPOINT = __WAYPOINT__;
const PAGE = `${WAYPOINT}/tablet/`;
const HERE = `${WAYPOINT}/tablet/here`;

class WayPointView extends AppView {
  constructor(props) {
    super(props);
    this.room = FSComponent.createRef();
    this.line = FSComponent.createRef();
    this.frame = null;
    this.timer = null;
    this.silent = 0;
    this.typing = false;
    this.heard = (e) => this.hear(e);
  }

  render() {
    return FSComponent.buildComponent('div', { class: 'waypoint-app' },
      FSComponent.buildComponent('div', { class: 'waypoint-app__line', ref: this.line }, "wayPoint isn't running on this PC. Start it, and this page opens by itself."),
      FSComponent.buildComponent('div', { class: 'waypoint-app__room', ref: this.room }));
  }

  onAfterRender(node) {
    super.onAfterRender(node);
    window.addEventListener('message', this.heard);
  }

  onOpen() { super.onOpen(); this.start(); }
  onResume() { super.onResume(); this.start(); }
  onPause() { this.stop(); super.onPause(); }
  onClose() { this.stop(); super.onClose(); }
  destroy() {
    window.removeEventListener('message', this.heard);
    this.stop();
    super.destroy();
  }

  start() { if (this.timer === null) this.askEvery(2000); }

  // Put away: nothing is asked, and nothing runs in a frame nobody sees.
  stop() {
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
    this.room.instance.appendChild(this.frame);
    this.line.instance.style.display = 'none';
    this.askEvery(5000);
  }

  drop() {
    this.keys(false);
    if (!this.frame) return;
    this.room.instance.removeChild(this.frame);
    this.frame = null;
    this.line.instance.style.display = '';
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
    if (held) Coherent.trigger('FOCUS_INPUT_FIELD', { title: 'wayPoint', description: '', default_text: '', is_numeric: false, is_efb: true });
    else Coherent.trigger('UNFOCUS_INPUT_FIELD', 'waypoint-field');
  }
}

class WayPointApp extends App {
  constructor() {
    super();
    this.BootMode = AppBootMode.COLD;
    this.SuspendMode = AppSuspendMode.SLEEP;
  }

  get name() { return 'wayPoint'; }
  get internalName() { return 'WayPointApp'; }
  get icon() { return `${FILES}/Assets/app-icon.svg`; }
  // Every aircraft.
  get compatibleAircraftModels() { return undefined; }
  async install() { await Efb.loadCss(`${FILES}/WayPointApp.css`).catch(() => {}); }
  // Without the tablet's bus: with it the library would listen to the sim's controls, which wayPoint has no use for.
  render() { return FSComponent.buildComponent(WayPointView, {}); }
}

Efb.use(WayPointApp);
