// wayPoint's small app in the tablet of MSFS 2024: an icon, one frame with wayPoint's own page, and one line when wayPoint
// isn't running. From the start of the flight it also shows wayPoint's cards over the cockpit (cards.js). It sets nothing in the aircraft
// or the flight, reads nothing in the sim, and sends nothing into the frame.
import { App, AppBootMode, AppSuspendMode, AppView, Efb } from '@efb/efb-api';
import { FSComponent } from '@microsoft/msfs-sdk';
import { Cards } from './cards.js';
import { LINE, WayPointFrame } from '../shared/frame.js';

const FILES = 'coui://html_ui/efb_ui/efb_apps/WayPointApp';
// Both put in by the build: wayPoint's own address, and a picture for each kind of card.
const WAYPOINT = __WAYPOINT__, ICONS = __CARD_ICONS__;

const cards = new Cards({
  waypoint: WAYPOINT,
  icons: ICONS,
  fetch: (address) => fetch(address),
  every: (run, ms) => setInterval(run, ms),
  end: (timer) => clearInterval(timer),
  listener: () => RegisterViewListener('JS_LISTENER_NOTIFICATIONS'),
  params: () => new PopUp.NotiticationParams(),
});

class WayPointView extends AppView {
  constructor(props) {
    super(props);
    this.room = FSComponent.createRef();
    this.line = FSComponent.createRef();
    this.page = new WayPointFrame({
      room: () => this.room.instance,
      line: () => this.line.instance,
      hold: () => Coherent.trigger('FOCUS_INPUT_FIELD', { title: 'wayPoint', description: '', default_text: '', is_numeric: false, is_efb: true }),
      release: () => Coherent.trigger('UNFOCUS_INPUT_FIELD', 'waypoint-field'),
    });
  }

  render() {
    return FSComponent.buildComponent('div', { class: 'waypoint-app' },
      FSComponent.buildComponent('div', { class: 'waypoint-app__line', ref: this.line }, LINE),
      FSComponent.buildComponent('div', { class: 'waypoint-app__room', ref: this.room }));
  }

  // The cards go on when the page is put away. Only its end is theirs, and a page made anew brings them back.
  onOpen() { super.onOpen(); cards.start(); this.page.start(); }
  onResume() { super.onResume(); this.page.start(); }
  onPause() { this.page.stop(); super.onPause(); }
  onClose() { this.page.stop(); super.onClose(); }
  destroy() { cards.stop(); this.page.stop(); super.destroy(); }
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
  async install() { cards.start(); await Efb.loadCss(`${FILES}/WayPointApp.css`).catch(() => {}); }
  // Without the tablet's bus: with it the library would listen to the sim's controls, which wayPoint has no use for.
  render() { return FSComponent.buildComponent(WayPointView, {}); }
}

Efb.use(WayPointApp);
