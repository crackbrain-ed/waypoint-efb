// wayPoint in a panel of the sim's toolbar: the same frame and the same line as in the tablet. It reads and sets nothing in the
// sim. TemplateElement and checkAutoload come with the sim's own scripts, which the page loads first.
import { LINE, WayPointFrame } from '../shared/frame.js';

// A name of its own: giving the keyboard back here leaves the tablet's field alone.
const FIELD = 'waypoint-panel-field';
// Asked for anew each time: the sim's panel puts them where it wants them.
const at = (id) => document.getElementById(id);

const page = new WayPointFrame({
  room: () => at('waypoint-room'),
  line: () => at('waypoint-off'),
  hold: () => Coherent.trigger('FOCUS_INPUT_FIELD', FIELD, '', '', '', false),
  release: () => Coherent.trigger('UNFOCUS_INPUT_FIELD', FIELD),
});
let sizer = null;

// The room reaches down to the panel's lower edge, whatever the sim puts around it: 100 % does not fill the panel there.
function fit() {
  const room = at('waypoint-room');
  const tall = Math.floor(at('WayPointPanel').getBoundingClientRect().bottom - room.getBoundingClientRect().top) - 2;
  if (tall > 100 && room.style.height !== `${tall}px`) room.style.height = `${tall}px`;
}

function open() {
  if (sizer !== null) return;
  at('waypoint-off').textContent = LINE;
  // The panel tells nobody that it was resized.
  sizer = setInterval(fit, 250);
  fit();
  page.start();
}

function close() {
  clearInterval(sizer);
  sizer = null;
  page.stop();
}

class WayPointPanel extends TemplateElement {
  connectedCallback() {
    super.connectedCallback();
    const ui = this.querySelector('ingame-ui');
    if (!ui) return;
    ui.addEventListener('panelActive', open);
    ui.addEventListener('panelInactive', close);
  }
}

window.addEventListener('unload', close);
window.customElements.define('waypoint-panel', WayPointPanel);
checkAutoload();
