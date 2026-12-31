const $ = (s, e = document) => e.querySelector(s), $$ = (s, e = document) => [...e.querySelectorAll(s)], calm = matchMedia("(prefers-reduced-motion: reduce)");
const FL = JSON.parse($("#flight").textContent);
const SCENES = { cover: "scenes/cover.js?v=1cb470ce", seat: "scenes/seat.js?v=539afc8f", blocks: "scenes/blocks.js?v=ce5d0bff", call: "scenes/call.js?v=a1195e37", touchdown: "scenes/touchdown.js?v=65a7c575", room: "scenes/room.js?v=b3694b94", seams: "scenes/seams.js?v=f37a402a", takeoff: "scenes/takeoff.js?v=ce7e41b6", tablet: "scenes/tablet.js?v=34dd1b1d", line: "scenes/line.js?v=8b7a84e3" };
const got = {}, load = (n) => got[n] ??= new Promise((ok, no) => {
  const s = document.createElement("script");
  s.src = SCENES[n];
  s.onload = ok;
  s.onerror = no;
  document.head.append(s);
});
const jobs = [], near = (e, fn) => {
  const j = { e, go() {
    jobs.splice(jobs.indexOf(j), 1);
    io.disconnect();
    return fn();
  } }, io = new IntersectionObserver((x) => {
    if (x.some((v) => v.isIntersecting) && jobs.includes(j)) j.go();
  }, { rootMargin: "700px 0px" });
  jobs.push(j);
  io.observe(e);
};
let quiet;
const later = (t = 450) => {
  clearTimeout(quiet);
  quiet = setTimeout(() => {
    if (!jobs.length || navigator.connection?.saveData) return;
    const far = (j2) => {
      const r = j2.e.getBoundingClientRect();
      return r.top > 0 ? r.top : 1e5 - r.top;
    }, j = jobs.reduce((a, b) => far(b) < far(a) ? b : a);
    (window.requestIdleCallback || setTimeout)(() => {
      if (jobs.includes(j)) Promise.resolve(j.go()).catch(() => {
      }).then(() => later(250));
      else later();
    });
  }, t);
};
addEventListener("scroll", () => later(), { passive: true });
addEventListener("load", () => begun.then(() => later(900)));
const begun = new Promise((ok) => {
  if (scrollY > 2 || location.hash) return ok();
  for (const k of ["scroll", "pointerdown", "keydown"]) addEventListener(k, ok, { once: true, passive: true });
});
begun.then(() => {
  const late = $(".late");
  late.replaceWith(late.content);
  demo.near();
  for (const box of ["#flows", "#away"]) new IntersectionObserver((x, io) => {
    if (!x.some((v) => v.isIntersecting)) return;
    io.disconnect();
    for (const e of $$("[data-srcset],[data-src]", $(box))) for (const a of ["srcset", "src"]) if (e.dataset[a]) e[a] = e.dataset[a];
  }, { rootMargin: box == "#flows" ? "900px 0px" : "-40px 0px" }).observe($(box));
});
const slim = matchMedia("(max-width:1039px)"), clamp = (v, a = 0, b = 1) => Math.min(b, Math.max(a, v)), ease = (v, a, b) => {
  const u = clamp((v - a) / (b - a));
  return u * u * (3 - 2 * u);
};
const stages = [], awake = () => document.dispatchEvent(new Event("visibilitychange"));
function turns(moving) {
  if (calm.matches) return;
  const H = innerHeight, W = stages.map((s) => {
    const b = s.e.getBoundingClientRect();
    return Math.max(0, Math.min(H, b.bottom) - Math.max(0, b.top));
  }), m = Math.max(...W);
  let look;
  stages.forEach((s, i) => {
    const go = W[i] > 0 && s.may() && (moving ? W[i] == m && W[i] > 0.7 * Math.min(H, s.e.offsetHeight) : W[i] > 40);
    if (go != s.on) {
      s.on = go;
      s.set(go);
      look = true;
    }
  });
  if (look) awake();
}
let rest;
const moved = () => {
  turns(true);
  clearTimeout(rest);
  rest = setTimeout(() => turns(false), 160);
};
const stage = (e, o, may = () => true) => {
  stages.push({ e, may, on: true, set: (v) => {
    o.still = !v;
  } });
  place();
}, plays = (e, s, may = () => true) => {
  stages.push({ e, may, on: true, set: (v) => v ? s.play() : s.pause() });
  place();
};
let pin, pin2, cover, desk, sill, off;
if (!calm.matches && !slim.matches) {
  const s = document.createElement("div");
  pin = document.createElement("div");
  s.className = "stage";
  pin.className = "pin wait";
  $("#top").before(s);
  s.append($("#top"), pin);
  pin.append($("#cover"), $("#press"));
  const q = document.createElement("div");
  pin2 = document.createElement("div");
  q.className = "stage2";
  pin2.className = "pin";
  $("#notes").before(q);
  q.append(pin2);
  pin2.append($("#notes"), $("#film"));
}
const unpin = () => {
  if (!pin) return;
  const s = pin.parentNode;
  $("#top").prepend($("#cover"));
  s.replaceWith($("#top"), $("#press"));
  pin = null;
  unpin2();
  for (const e of [$("#cover"), $("#press"), $(".taxi")]) e.style.transform = "";
  $("#screen").style.setProperty("--on", 1);
  $(".press .said").style.visibility = "";
  cover?.play();
  desk?.redraw();
};
const unpin2 = () => {
  if (!pin2) return;
  const s = pin2.parentNode;
  s.replaceWith($("#notes"), $("#film"));
  pin2 = null;
  for (const e of [$("#notes"), $("#takeoff"), $(".when")]) {
    e.style.transform = "";
    e.classList.toggle("gone", false);
  }
  $("#monitor").style.opacity = "";
  sill?.redraw();
};
load("cover").then(() => {
  cover = wayPointCover.mount($("#cover"), { still: false, words: () => $(innerWidth < 1040 ? "h1" : ".does").getBoundingClientRect().bottom - $("#top").getBoundingClientRect().top });
});
near($("#press"), () => load("room").then(() => {
  const m = wayPointRoom.mount;
  desk = m($("#desk"), { mode: "day", open: !!pin, screen: $("#screen"), words: $(".intro p"), hint: $(".pressit span"), label: "Drawing: a desk in the late afternoon. Low sun comes through the window and falls on the wall behind the screen; " + (innerWidth < 1040 ? "" : "a model airliner hangs on two strings; ") + "a side stick and a cup of coffee stand on the table." });
  m($("#table"), { mode: "top", paper: $("#paper"), label: "Drawing: the same table from above, with a tablet, a list on a sheet of paper, a pencil and coffee. The shade of the model airliner lies across it." });
  pin?.classList.remove("wait");
  place();
  sill = m($("#window"), { mode: "sill", open: !!pin2, screen: $("#monitor"), label: "Drawing: the window of the same room from the front, a runway outside, and a large screen before it." });
  near($("#night"), () => {
    const o = { mode: "night", paper: $("#facts"), label: "Drawing: the same room at night, a desk lamp is on." };
    if (!calm.matches) {
      m($("#night"), { ...o, label: "", dim: true });
      lit = Object.assign(document.createElement("div"), { className: "scene lit" });
      $("#night").after(lit);
    }
    m(lit || $("#night"), o);
    place();
  });
}), () => unpin());
near($("#seat"), () => load("seat").then(() => {
  const o = { still: false };
  wayPointSeat.mount($("#seat"), o);
  stage($("#seat"), o);
}));
near($("#film"), () => {
  if ($("[data-film]").dataset.film) return;
  return load("takeoff").then(() => {
    off = { still: true, t: calm.matches ? void 0 : 0.6 };
    const s = wayPointTakeoff.mount($("#takeoff"), off);
    if (calm.matches) return;
    waits.push(() => {
      const b = $("#takeoff").getBoundingClientRect();
      if (b.bottom < 0 || (pin2 ? through() < 0.97 : b.bottom > innerHeight + 8 || b.top < -innerHeight * 0.5)) return;
      off.still = false;
      off.t = void 0;
      s.at(0.6);
      stage($("#takeoff"), off, () => !pin2 || through() >= 0.97);
      return true;
    });
    place();
  });
});
// The view outside the cockpit goes with the phase chosen, also when it was chosen before the drawing was there.
let outside = "cruise", cabin;
near($("#cabin"), () => load("tablet").then(() => {
  const e = $("#cabin"), s = cabin = wayPointTablet.mount(e, { still: calm.matches, place: outside });
  if (!calm.matches) plays(e, s);
}));
near($("#lake"), () => load("call").then(() => {
  const s = wayPointCall.mount($("#lake"), { still: false, words: () => Math.max(...$$(".freq,.calling h2").map((e) => e.getBoundingClientRect().bottom)) - $("#call").getBoundingClientRect().top });
  plays($("#lake"), s);
}));
near($("#line"), () => Promise.all([load("line"), document.fonts.load("13px B612")]).then(() => {
  const e = $("#line"), foot = $(".ln-foot"), s = wayPointLine.mount(e, { still: calm.matches, flight: FL, line: $(".ln-room", e), says: $(".ln-says", e), views: $$(".ln-views button", e), phases: $$(".ln-phases button", foot), play: $(".ln-play", foot) });
  $(".ln-play", foot).hidden = calm.matches;
  if (!calm.matches) plays(e, s);
}));
const waits = [], arrive = (host, sec, file, name, start, done, from) => near($(host), () => {
  const e = $(sec), r = $(host), o = { still: !calm.matches, t: calm.matches ? void 0 : from, [done]() {
    e.classList.remove("inair");
  } };
  if (!calm.matches) e.classList.add("inair");
  r.addEventListener(start, () => e.classList.add("inair"));
  load(file).then(() => {
    o.words = () => {
      const a = $(sec + " p").getBoundingClientRect(), under = $(sec + " .closing ul")?.getBoundingClientRect() ?? a, b = r.getBoundingClientRect();
      return { right: a.right - b.left, bottom: under.bottom - b.top + 8 };
    };
    const s = window[name].mount(r, o);
    if (!calm.matches) {
      waits.push(() => {
        const b = r.getBoundingClientRect();
        if (b.bottom < innerHeight * 0.4) {
          e.classList.remove("inair");
          return;
        }
        if (b.bottom > innerHeight + 8 && b.top > 60) return;
        o.still = false;
        o.t = void 0;
        s.play();
        s.at(from);
        stage(r, o);
        return true;
      });
      place();
    }
  });
});
$("#landagain").hidden = false;
$("#landagain").onclick = () => {
  const y = topOf($("#runway")) - 52;
  if (y < 0) scrollBy({ top: y, behavior: "instant" });
  requestAnimationFrame(() => requestAnimationFrame(() => $("#runway canvas")?.click()));
};
{
  // The first sentence and "Keep them open" are the app's own.
  const box = $("#closing"), apps = $$("li", box), line = $("[role=status]", box), left = $("#closein"), button = $("button", box);
  let state = "open", timer;
  const to = (next, words, label) => {
    state = next;
    line.textContent = words;
    left.textContent = "";
    button.textContent = label;
    button.setAttribute("aria-disabled", String(next == "closing"));
  }, shut = (i) => {
    apps[i].classList.add("shut");
    if (i == apps.length - 1) to("done", "Your apps are closed.", "Once more");
    else timer = setTimeout(shut, 450, i + 1);
  }, count = (s) => {
    left.textContent = ` in ${s} s`;
    timer = setTimeout(() => {
      if (s > 1) return count(s - 1);
      to("closing", "MSFS closed. Closing your apps.", "Keep them open");
      shut(1);
    }, 1e3);
  };
  button.onclick = () => {
    // As in the app: once they are closing there is nothing to press.
    if (state == "closing") return;
    clearTimeout(timer);
    if (state == "open") {
      apps[0].classList.add("shut");
      to("count", "MSFS closed. Closing your apps", "Keep them open");
      count(5);
    } else if (state == "count") to("done", "The others stay open.", "Once more");
    else {
      for (const a of apps) a.classList.remove("shut");
      to("open", "", "Close MSFS");
    }
  };
}
arrive("#runway", "#landing", "touchdown", "wayPointTouchdown", "landing", "onTouchdown", 3.4);
arrive("#stand", "#blocks", "blocks", "wayPointBlocks", "parking", "onBlocks", 4.4);
const screen = $("#screen"), said = $("#said"), steps = $$("#steps button"), shots = $$(".shot", screen), hot = $(".dispatch", screen), nets = $("#nets"), next = $("#next");
const SAY = [
  ["You choose your flight", "VATSIM or Offline is up to you. Press Dispatch, and wayPoint takes over."],
  ["wayPoint books it", "You press nothing. If the airline’s site wants a security check, wayPoint calls you, then goes on by itself."],
  ["wayPoint gets the plan", "Your SimBrief plan is generated, then filed on VATSIM."],
  ["wayPoint starts everything", "Weather, the sim, vPilot and Pegasus, in the right order. It also connects you to VATSIM."],
  ["You are ready to fly", "All you did was press Dispatch. Boarding has begun."]
], ALONE = { 2: "Your SimBrief plan is generated, then wayPoint reads it.", 3: "Weather, the sim and Pegasus, in the right order." };
// One entry for each picture of the story: its step, the second it comes and the clock it shows.
const STORY = [[0, 0, FL.readyT], [1, 0, FL.bookT], [2, 4, FL.planT], [3, 8, FL.launchT], [3, 10.5, FL.appsT], [4, 13, FL.standT]], END = STORY.length - 1;
const demo = (() => {
  let at = -1, want = 0, alone = 0, going = false, seen = true, t = 0, asked = 0, last = 0, told = "";
  const step = () => STORY[at][0], of = (n, a = alone) => shots[n + a * STORY.length];
  // The picture is there to be shown; false when it did not come: the next call asks for it again.
  const got = (e) => {
    for (const x of $$("[data-srcset],[data-src]", e)) for (const a of ["srcset", "src"]) if (x.dataset[a]) {
      x[a] = x.dataset[a];
      delete x.dataset[a];
    }
    return $("img", e).decode().then(() => true, () => {
      if (!e.matches(".on")) for (const x of $$("[srcset],[src]", e)) for (const a of ["srcset", "src"]) if (x.hasAttribute(a)) {
        x.dataset[a] = x.getAttribute(a);
        x.removeAttribute(a);
      }
      return false;
    });
  };
  const fetchAll = async (a) => {
    for (let n = 0; n <= END; n++) await got(of(n, a));
  };
  const button = () => next.textContent = at == 0 ? "Press Dispatch" : at == END ? "Start again" : calm.matches ? "Next" : going ? "Pause" : "Play";
  const clock = (m) => {
    const c = String(Math.floor(m / 60)).padStart(2, "0") + ":" + String(Math.floor(m % 60)).padStart(2, "0");
    if ($("#press").dataset.clock == c) return;
    $("#press").dataset.clock = c;
    tell();
  };
  const put = (n) => {
    const old = $(".shot.on", screen), now = of(n);
    at = n;
    if (n == END) going = false;
    if (old != now) {
      for (const s of shots) {
        s.classList.toggle("on", s == now);
        s.classList.toggle("was", s == old && !calm.matches);
        s == now ? s.removeAttribute("aria-hidden") : s.setAttribute("aria-hidden", "true");
      }
    }
    screen.removeAttribute("aria-busy");
    screen.dataset.step = step();
    steps.forEach((b, i) => i == step() ? b.setAttribute("aria-current", "step") : b.removeAttribute("aria-current"));
    const say = [...SAY[step()]];
    if (alone && ALONE[step()]) say[1] = ALONE[step()];
    if (told != say.join()) {
      said.replaceChildren(...say.map((x, i) => Object.assign(document.createElement("p"), { className: i ? "plain" : "pilot", textContent: x })));
      if (n == END) said.lastChild.append(" ", Object.assign(document.createElement("a"), { href: "#flows", textContent: "Choose what wayPoint does in Flows" }));
    }
    told = say.join();
    hot.hidden = nets.hidden = n != 0;
    hotspots();
    if (!going || !n) clock(min(STORY[n][2]));
    button();
  };
  // The step changes only when its picture can be shown, so the monitor is never empty.
  const go = (n, a = alone) => {
    const was = alone;
    want = n;
    alone = a;
    const e = of(n);
    screen.setAttribute("aria-busy", "true");
    return got(e).then((came) => {
      if (want != n || alone != a) return;
      if (came) return put(n);
      alone = was;
      want = at;
      t = STORY[at][1];
      screen.removeAttribute("aria-busy");
      stop();
    });
  };
  const hotspots = () => {
    const P = FL.press[slim.matches ? "p" : "w"][alone], lay = (e, b) => ["left", "top", "width", "height"].forEach((k, i) => e.style[k] = b[i] + "%");
    lay(hot, P.go);
    [...nets.children].forEach((b, i) => {
      lay(b, i ? P.offline : P.online);
      b.setAttribute("aria-checked", String(i == alone));
      b.tabIndex = i == alone ? 0 : -1;
    });
    screen.style.setProperty("--gox", P.go[0] + P.go[2] / 2);
    screen.style.setProperty("--goy", P.go[1]);
  };
  const tick = (now) => {
    asked = 0;
    if (!going || !seen) return;
    // A tab that was hidden goes on where it was.
    t = at ? t + Math.min(250, now - last) / 1e3 : 0;
    last = now;
    if (at && at != want) t = Math.min(t, STORY[want][1]);
    else if (at && t >= STORY[at + 1][1]) {
      if (at + 1 == END) t = STORY[END][1];
      go(at + 1);
    }
    if (at) {
      const a = min(STORY[at - 1][2]), b = min(STORY[at][2]);
      clock(a + (b - a) * clamp((t - STORY[at][1]) / 0.8));
    }
    run();
  };
  const run = () => {
    if (asked || !going || !seen) return;
    last = performance.now();
    asked = requestAnimationFrame(tick);
  };
  const stop = () => {
    going = false;
    if (at > 0) {
      want = at;
      screen.removeAttribute("aria-busy");
    }
    if (at >= 0) clock(min(STORY[at][2]));
    button();
  };
  const show = (n) => {
    stop();
    t = STORY[n][1];
    return go(n);
  };
  const dispatch = () => {
    if (want) return;
    t = 0;
    going = !calm.matches;
    go(1).then(run);
    if (pin && scrollY < $("#top").offsetHeight - 2) toDesk();
    else see();
    next.focus({ preventScroll: true });
  };
  const see = () => {
    const r = screen.getBoundingClientRect(), y = innerWidth < 720 ? r.top - $(".said").offsetHeight - 58 : r.height > innerHeight - 60 ? r.top + r.height * (innerWidth < 1040 ? 0.24 : 0) - 60 : r.top - 60;
    if (Math.abs(y) > 12 && (innerWidth < 1040 || r.top < 52 || r.top > innerHeight * 0.4)) scrollBy({ top: y, behavior: calm.matches ? "auto" : "smooth" });
  };
  const choose = (a) => {
    if (want || a == alone) return;
    go(0, a).then(() => fetchAll(a));
    [...nets.children][a].focus({ preventScroll: true });
  };
  return { play() {
    seen = true;
    run();
  }, pause() {
    seen = false;
  }, near() {
    new IntersectionObserver((x, io) => {
      if (!x.some((v) => v.isIntersecting)) return;
      io.disconnect();
      fetchAll(alone);
    }, { rootMargin: "-40px 0px" }).observe($("#press"));
  }, start() {
    $("#steps").hidden = next.hidden = false;
    put(0);
    [...nets.children].forEach((b, i) => {
      b.onclick = () => choose(i);
      b.onpointerenter = () => got(of(0, i));
    });
    nets.onkeydown = (e) => {
      if (!/^Arrow/.test(e.key)) return;
      e.preventDefault();
      choose(1 - alone);
    };
    hot.onclick = dispatch;
    next.onclick = () => {
      if (at == 0) return dispatch();
      if (at == END) return show(0);
      if (calm.matches) return show(at + 1);
      if (going) return stop();
      going = true;
      button();
      run();
    };
    // A press on the monitor stops the story until Play.
    screen.addEventListener("click", (e) => {
      if (at > 0 && !e.target.closest(".hot")) stop();
    });
    steps.forEach((b, i) => b.onclick = () => show(STORY.findIndex((s) => s[0] == i)));
    slim.addEventListener("change", hotspots);
    calm.addEventListener("change", () => calm.matches ? stop() : button());
    plays(screen, this, () => !pin || scrollY > $("#top").offsetHeight * 0.9);
  } };
})();
const page = $("#flowpage"), wide = matchMedia("(min-width:1300px)"), NAME = ["Book the flight", "File the plan", "Start your apps", "Connect to the network", "Send the report"], mine = [1, 1, 1, 1, 1], ALT = page.alt;
const sw = NAME.map((n, i) => {
  const b = Object.assign(document.createElement("button"), { type: "button", className: "hot switch" });
  b.setAttribute("role", "switch");
  b.setAttribute("aria-label", n);
  b.onclick = () => {
    mine[i] ^= 1;
    b.setAttribute("aria-checked", String(!!mine[i]));
    const k = mine.join(""), p = new Image();
    p.src = "img/flows/" + (wide.matches ? "w" : "p") + k + ".webp";
    p.decode().catch(() => {
    }).then(() => k == mine.join("") && flows(true));
  };
  $("#glass").append(b);
  return b;
});
function flows(told) {
  const k = mine.join(""), A = FL.flows[wide.matches ? "w" : "p"][k], no = NAME.filter((n, i) => !mine[i]);
  if (told) {
    page.previousElementSibling.srcset = "img/flows/w" + k + ".webp";
    page.src = "img/flows/p" + k + ".webp";
  }
  page.alt = no.length ? "Flows in wayPoint. wayPoint does " + (6 - no.length) + " of 6 steps. Yours: " + no.join(", ").toLowerCase() + "." : ALT;
  if (told) $("#flowsaid").textContent = "wayPoint does " + (6 - no.length) + " of 6 steps.";
  page.style.aspectRatio = "100/" + A.h;
  sw.forEach((b, i) => {
    b.setAttribute("aria-checked", String(!!mine[i]));
    Object.assign(b.style, { left: A.x + "%", width: A.w + "%", top: A.y[i] + "%", height: A.s + "%" });
  });
}
flows();
wide.addEventListener("change", () => flows());
const swap = (box, b) => {
  box.classList.toggle("changed", b);
  $$(".shot", box).forEach((s, i) => i == +b ? s.removeAttribute("aria-hidden") : s.setAttribute("aria-hidden", "true"));
};
$$(".try").forEach((e) => e.hidden = false);
const phone = $("#phone"), back = $(".back"), again = $(".again"), away = (v) => {
  swap(phone, !v);
  back.hidden = !v;
  again.hidden = v;
  $("#away").dataset.clock = v ? FL.awayT : FL.backT;
  tell();
};
back.onclick = () => {
  away(true);
  away(false);
  again.focus({ preventScroll: true });
  $("#backsaid").textContent = `${FL.backT}Z. On VATSIM again. ${FL.radar}, ${FL.freq}, likely in ${FL.backMin} min.`;
};
again.onclick = () => {
  away(true);
  back.focus({ preventScroll: true });
  $("#backsaid").textContent = `${FL.awayT}Z. Away. Be back in about ${FL.awayMin} min.`;
};
let lit;
const SEAM = [["up", "#sim"], ["cabin", "#away"], ["climb", "#call"], ["descend", "#landing"], ["lamps", "#blocks"], ["wet", "#approaches"], ...pin ? [] : [["blind", "#press"], ["frame", "#film"]]], seams = [];
if (!calm.matches) begun.then(() => {
  for (const [k, id] of SEAM) near($(id), () => load("seams").then(() => {
    seams.push([$(id), wayPointSeams.mount(k, $(id))]);
    place();
  }));
});
const topOf = (e) => e.getBoundingClientRect().top;
function view(M, q, wall, scene, h) {
  const W = innerWidth, H = innerHeight, P = M.pane, l = Math.max(P[0][0], P[3][0]), r = Math.min(P[1][0], P[2][0]), t = Math.max(P[0][1], P[1][1]), b = Math.min(P[2][1], P[3][1]);
  const cx = (l + r) / 2, cy = (t + b) / 2, Z = Math.max(W / (r - l), H / (b - t)) * 1.03, z = Math.pow(Z, 1 - q), k = (z - 1) / (Z - 1), x = k * (W / 2 - Z * cx), y = k * (H / 2 - Z * cy);
  wall.style.transform = k ? "translate(" + x + "px," + y + "px) scale(" + z + ")" : "none";
  const [A, B, C, D] = M.hole, f = Math.max((D - B) / h * 1.04, scene.id == "takeoff" ? (C - A) / W * 1.02 : 0), X0 = Math.max(0, x + z * A), X1 = Math.min(W, x + z * C), Y0 = Math.max(0, y + z * B), Y1 = Math.min(H, y + z * D), s = Math.max(1 + (f - 1) * (1 - k), (Y1 - Y0 + 2) / h, (X1 - X0 + 2) / W), mid = (v, a, b2) => Math.max(b2, Math.min(a, v));
  scene.style.transform = "translate(" + mid((1 - k) * (C - W * f), X0, X1 - W * s) + "px," + mid((1 - k) * (B - (D - B) * 0.02), Y0, Y1 - h * s) + "px) scale(" + s + ")";
  return z;
}
function room() {
  const M = desk?.view();
  if (!pin || !M?.pane) return;
  const h = $("#top").offsetHeight, p = clamp(scrollY / h), z = view(M, ease(p, 0.03, 1), $("#press"), $("#cover"), h);
  $("#screen").style.setProperty("--on", (1 - ease(z, 2.1, 3.3)).toFixed(3));
  $(".press .said").style.visibility = z > 1.35 ? "hidden" : "";
  $(".taxi").style.transform = "translateY(" + -Math.round(p * h * 1.1) + "px)";
  desk.hold(p < 1);
  if (cover?.play) p < 0.03 ? cover.play() : cover.pause();
}
const through = () => pin2 ? clamp(-topOf(pin2.parentNode) / innerHeight) : 1;
function leave() {
  const M = sill?.view(), p = through(), n = $("#notes");
  if (!pin2) return;
  if (!M?.pane) {
    n.classList.toggle("gone", p >= 0.6);
    return;
  }
  const z = view(M, 1 - ease(p, 0.1, 0.97), n, $("#takeoff"), $("#takeoff").offsetHeight);
  $("#monitor").style.opacity = (1 - ease(z, 1.25, 1.9)).toFixed(3);
  n.classList.toggle("gone", p >= 0.97);
  $(".when").classList.toggle("gone", p < 0.97);
  sill.hold(p > 0);
}
let due;
function place() {
  if (due) return;
  due = requestAnimationFrame(() => {
    due = 0;
    const H = innerHeight;
    room();
    leave();
    for (const [e, s] of seams) {
      const p = 1 - topOf(e) / H;
      if (p > -0.6 && p < 1.8) s.update(p);
    }
    if (!calm.matches) {
      const c = $("#seat canvas"), p = 1 - topOf($("#seat")) / H;
      if (c && p > -0.2 && p < 2) {
        c.style.transformOrigin = "50% 34%";
        c.style.transform = `scale(${1 + (slim.matches ? 0.3 : 0.55) * (1 - ease(p, 0.15, 1))})`;
      }
      if (lit) {
        const p2 = 1 - topOf($("#facts")) / H;
        lit.style.opacity = ease(p2, -0.12, 0.14);
      }
    }
    for (let i = waits.length; i--; ) if (waits[i]()) waits.splice(i, 1);
    moved();
    where();
  });
}
addEventListener("scroll", place, { passive: true });
addEventListener("resize", place);
slim.addEventListener("change", () => {
  unpin();
  unpin2();
  place();
});
const toDesk = () => scrollTo({ top: $("#top").offsetHeight, behavior: "instant" });
addEventListener("click", (e) => {
  if (pin && e.target.closest('a[href="#press"]')) {
    e.preventDefault();
    toDesk();
    $("#screen").querySelector(".dispatch").focus({ preventScroll: true });
  }
});
$("#press").addEventListener("focusin", (e) => {
  if (pin && e.target.matches(":focus-visible") && scrollY < $("#top").offsetHeight - 2) toDesk();
});
if (pin && location.hash == "#press") toDesk();
const min = (t) => +t.slice(0, 2) * 60 + +t.slice(3), bar = $("#bar");
let here = $("#top");
function tell() {
  const t = here.dataset.clock, p = Math.max(0, Math.min(1, (min(t) - min(FL.readyT)) / (min(FL.blocksT) - min(FL.readyT))));
  $("#clock").textContent = t + "Z";
  bar.style.setProperty("--p", p);
}
const ALL = $$("main section");
function where() {
  const y = innerHeight * 0.45;
  let n = ALL[0];
  for (const e of ALL) {
    const t = pin && e.id == "press" ? $("#top").offsetHeight - scrollY : pin2 && e.id == "film" ? topOf(pin2.parentNode) + innerHeight : topOf(e);
    if (t <= y) n = e;
  }
  if (n != here) {
    here = n;
    tell();
  }
  const s = n.id != "top";
  bar.classList.toggle("shown", s);
  bar.inert = !s;
}
/** A row of choices, as radio buttons: a press or an arrow key chooses. */
function choices(row, chosen) {
  const all = $$("[role=radio]", row), set = (i, focus) => {
    all.forEach((b, n) => {
      b.setAttribute("aria-checked", String(n == i));
      b.tabIndex = n == i ? 0 : -1;
    });
    if (focus) all[i].focus({ preventScroll: true });
    chosen(i);
  };
  all.forEach((b, i) => b.onclick = () => set(i));
  row.addEventListener("keydown", (e) => {
    const by = { ArrowRight: 1, ArrowDown: 1, ArrowLeft: -1, ArrowUp: -1 }[e.key];
    if (!by || e.altKey || e.ctrlKey || e.metaKey) return;
    e.preventDefault();
    set((all.indexOf(e.target) + by + all.length) % all.length, true);
  });
}
/** Another picture in the place of the one shown, once it is there; what was chosen last wins. */
function another(picture, wideSrc, src, alt, then = () => {}) {
  const s = $("source", picture), img = $("img", picture), p = new Image(), mine = picture.dataset.asked = src;
  p.src = matchMedia(s.media).matches ? wideSrc : src;
  p.decode().then(() => {
    if (picture.dataset.asked != mine) return;
    s.srcset = wideSrc;
    img.src = src;
    img.alt = alt;
    then();
  }, () => {});
}
{
  const CALLS = [["radar", "Amsterdam Radar", "134.375", "19:10", "On the planned descent."], ["app", "Schiphol Approach", "121.205", "19:16", "On the planned descent."], ["twr", "Schiphol Tower", "118.280", "19:27", "Approach to runway 18R."]];
  const turn = $("#turn"), clear = $(".clear", turn), freq = $(".freq");
  let who = 0, cleared = false, leg = false;
  const show = (told) => {
    const [id, name, on, clock, then] = CALLS[who], k = id + (cleared ? "-clear" : "") + (leg ? "-leg" : ""), gone = cleared;
    another($("picture", turn), "img/call/w-" + k + ".webp", "img/call/p-" + k + ".webp", `wayPoint, ${clock}Z. ${gone ? then : `Your turn: ${name} wants to talk to you. XMP123, contact me on ${on} please.`} ${leg ? "The line shows the whole flight." : "The next controllers and the landing stand on the line ahead."}`, () => {
      turn.classList.toggle("cleared", gone);
      clear.hidden = gone;
      freq.textContent = on;
      freq.classList.toggle("over", gone);
      $("#call").dataset.clock = clock;
      tell();
      $("#callsaid").textContent = told ?? (gone ? `Cleared. ${then}` : `${name} wants to talk to you. Contact on ${on}.`);
    });
  };
  choices($("#who"), (i) => {
    who = i;
    cleared = false;
    show();
  });
  choices($("#lineas"), (i) => {
    leg = i == 1;
    show(leg ? "The line shows the whole flight." : "The line shows this phase.");
  });
  clear.onclick = () => {
    // The controller chosen last is not in the picture yet.
    if (freq.textContent != CALLS[who][2]) return;
    cleared = true;
    $("#who [aria-checked=true]").focus({ preventScroll: true });
    show();
  };
  clear.hidden = $("#lineas").hidden = false;
}
{
  // The words and limits of src/WayPoint.Core/Insights/Touchdown.cs.
  const bar = $("#gbar"), judge = () => {
    const g = +(+bar.value).toFixed(2), hard = +$("#gtype [aria-checked=true]").dataset.hard, word = g >= hard ? "hard" : g > 1.5 ? "firm" : g >= 1.2 ? "good" : "soft";
    $("#gfig").textContent = g.toFixed(2);
    $("#gword").textContent = word;
    $("#ghard").textContent = `Hard from ${hard} G`;
    bar.setAttribute("aria-valuetext", `${g.toFixed(2)} G, ${word}`);
  };
  bar.oninput = judge;
  choices($("#gtype"), judge);
  // Each landing after the first has its own G, most of them soft to firm.
  $("#runway").addEventListener("click", () => {
    bar.value = (1.04 + Math.random() ** 2 * 1.7).toFixed(2);
    judge();
  });
}
{
  const pic = $("#altpic"), QNH = $("img", pic).alt;
  choices($("#alt"), (i) => another(pic, i ? "img/now-std.webp" : "img/now.webp", i ? "img/now-p-std.webp" : "img/now-p.webp", i ? "wayPoint, 17:02Z: 12,600 ft, STD. Top of climb in about 13 min." : QNH));
}
{
  // The words of the cards are those of the app; their looks are in tablet/app/cards.js.
  const AT = [
    ["stand", "stand", "16:38", "Off blocks in 7 min. 156 of 156 on board.", "green", "Ready at the stand", "Boarding and fuelling are done."],
    ["climb", "climb", "17:02", "12,600 ft, QNH 1018 marked as wrong. Set standard.", "red", "Wrong altimeter setting", "Set standard. You are above the transition level."],
    ["cruise", "cruise", "17:36", "752 NM to go. Severe turbulence near BABIT in about 5 min.", "blue", "ATC ahead in about 5 min", "LHCC_CTR · Budapest Control · 120.380. Likely: sector levels aren't known."],
    ["descent", "descent", "19:10", "Contact on 134.375. Runway 18R in 106 NM.", "blue", "EHAA_ALL_CTR on 134.375", "XMP123, contact me on 134.375 please."],
    ["landing", "taxi", "19:36", "On blocks about 19:47Z. Landing 150 ft/min.", "green", "Your landing", "Landing rate 150 ft/min, 1.2 G."]
  ], card = $("#card");
  choices($("#phase"), (i) => {
    const [id, place, clock, alt, tone, title, text] = AT[i];
    another($("#cabin picture"), "img/sim/w-" + id + ".webp", "img/sim/p-" + id + ".webp", `wayPoint as the sim’s tablet shows it, ${clock}Z. ${alt}`, () => {
      outside = place;
      cabin?.place(place);
      card.dataset.tone = tone;
      for (const s of $$("svg", card)) s.toggleAttribute("hidden", s.dataset.at != id);
      $("b", card).textContent = title;
      $("span", card).textContent = text;
      $("#sim").dataset.clock = clock;
      tell();
    });
  });
}
// One question open at a time; without the script all answers stand open.
{
  const asks = $$("#asks .ask"), show = (one) => asks.forEach((e) => {
    const on = e == one;
    e.classList.toggle("now", on);
    e.querySelector("button").setAttribute("aria-expanded", on);
    e.querySelector(".seen").hidden = !on;
  });
  asks.forEach((e, i) => {
    const h = e.querySelector("h3"), b = Object.assign(document.createElement("button"), { type: "button", textContent: h.textContent });
    e.querySelector(".seen").id = "seen" + i;
    b.setAttribute("aria-controls", "seen" + i);
    b.addEventListener("click", () => show(e));
    h.replaceChildren(b);
  });
  show(asks[0]);
}
demo.start();
away(true);
place();
const film = $("[data-film]");
if (film.dataset.film) {
  const v = Object.assign(document.createElement("video"), { src: film.dataset.film, poster: "img/takeoff-still.webp", controls: true, preload: "none", playsInline: true });
  v.setAttribute("aria-label", "Film: one flight with wayPoint");
  film.replaceChildren(v);
  $(".when").hidden = true;
}
