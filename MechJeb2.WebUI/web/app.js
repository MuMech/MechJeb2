// MechJeb's windows in a browser, drawn with ui-sdk's web components (uisdk/, vendored by vendor-uisdk.py) from the agent
// bridge's diff snapshot (GET /snapshot?since=n), and driven through it (POST /act). Served by MechJeb2.WebUI.dll.
// Setting a component's property commits quietly (no event), so every change event here is a person's: it becomes an act.
import "./uisdk/web/button.js";
import "./uisdk/web/checkbox.js";
import "./uisdk/web/switch.js";
import "./uisdk/web/input.js";
import "./uisdk/web/number-input.js";
import "./uisdk/web/toggle.js";
import "./uisdk/web/select.js";
import "./uisdk/web/segmented-control.js";
import "./uisdk/web/alert-dialog.js";
import { applyTheme } from "./theme.js";
import { placeWindows, keepPlace, fitMain, arrange } from "./move.js";
import { setupMenu } from "./webmenu.js";

const POLL_MS = 500;
const $ = id => document.getElementById(id);
const main = $("main"), conn = $("conn"), login = $("login");
$("arrange").addEventListener("click", () => arrange(main));
const menu = setupMenu($("winmenu"), $("menu"), () => token);

// The token: from the URL's fragment (which the browser never sends), then kept for this tab only, and taken off the address bar.
// A URL with a new token on the open page (only its fragment changed) is no new load: hashchange takes it.
let token = null;
function tokenFromHash() {
  const m = /(?:^#|&)token=([^&]+)/.exec(location.hash);
  if (!m) return false;
  token = decodeURIComponent(m[1]);
  sessionStorage.setItem("mechjeb-token", token);
  history.replaceState(null, "", location.pathname + location.search);
  return true;
}
if (!tokenFromHash()) token = sessionStorage.getItem("mechjeb-token");

// What the page holds: each window's head and its controls by ref, in the order of its last full list.
// view: the window's elements, made again (null) when its list changes; box: its element on the page.
const windows = new Map(); // ref -> { head, order: [ref], controls: Map(ref -> control), view, box }
let since = 0, session = null, timer = null, inFlight = false, dialogShown = null, themeShown = null;

const el = (tag, attrs, ...kids) => {
  const e = document.createElement(tag);
  for (const [k, v] of Object.entries(attrs || {})) if (v != null && v !== false) e.setAttribute(k, v === true ? "" : v);
  for (const k of kids) if (k != null) e.append(k);
  return e;
};

function status(text, cls) {
  conn.textContent = text;
  conn.className = "stat " + (cls || "");
}

// Sends steps to /act; a refusal shows in the status line. The next poll shows what the game made of it.
async function act(steps) {
  try {
    const r = await fetch("/act", {
      method: "POST", cache: "no-store",
      headers: { "Content-Type": "application/json", "X-Agent-Token": token },
      body: JSON.stringify({ steps: steps.map(s => (s.args ? { ...s, args: s.args.map(String) } : s)) }),
    });
    if (r.status === 403) { stop("the token was refused"); return; }
    const j = await r.json();
    if (j.error) status(j.error.message || String(j.error), "bad");
  } catch (e) {
    status("no game", "bad");
  }
  poll();
}
const actOn = (c, action, args) => act([{ ref: c.ref, action, args }]);

const segmentKinds = new Set(["choice", "tabs", "cycle", "switch3", "toggles"]);
const fieldKinds = new Set(["number", "stepper", "text", "time", "inline"]);
const numberOf = v => (v != null && v !== "" && isFinite(+v) ? +v : null);
const holds = e => e.contains(document.activeElement);

// One control's element, drawn with a ui-sdk component and without its label (the window's layout shows the label as its own text);
// its update(c) writes the game's value without an event.
function ctlOf(c) {
  let ui, set;
  switch (c.kind) {
    case "button": {
      const b = el("button");
      ui = el("ui-button", { class: "ctl btn" }, b);
      ui.addEventListener("action", () => actOn(c, "press"));
      // an icon button (Close, Undo, Edit…) shows the game's icon, tinted as its text, its label as its tooltip (the game's); else
      // its label, or a word for its icon
      const icon = c.icon != null ? iconEl(c.icon) : null;
      if (icon) { b.append(icon); b.classList.add("iconbtn"); if (c.label) b.title = c.label; }
      set = c => {
        if (!icon) b.textContent = c.id === "Close" ? "✕" : c.label || iconText(c);
        b.disabled = !!c.disabled;
      };
      break;
    }
    case "chip": {
      const b = el("button");
      ui = el("ui-toggle", { class: "ctl chip" }, b);
      ui.addEventListener("pressedchange", e => actOn(c, "set", [e.detail.value]));
      set = c => { ui.pressed = c.value === "true"; b.textContent = c.label || ""; b.disabled = !!c.disabled; };
      break;
    }
    case "switch": case "checkbox": {
      const tag = c.kind === "switch" ? "ui-switch" : "ui-checkbox";
      ui = el(tag, { class: "ctl tick" }, el(tag === "ui-switch" ? "ui-switch-thumb" : "ui-checkbox-indicator", { "aria-hidden": "true" }));
      ui.addEventListener("checkedchange", e => actOn(c, "set", [e.detail.value]));
      set = c => { ui.checked = c.value === "true"; ui.disabled = !!c.disabled; };
      break;
    }
    case "disclosure": {
      const b = el("button");
      ui = el("ui-toggle", { class: "ctl fold" }, b);
      ui.addEventListener("pressedchange", () => actOn(c, "toggle"));
      set = c => { ui.pressed = c.value === "open"; b.textContent = (c.value === "open" ? "▾ " : "▸ ") + (c.label || ""); };
      break;
    }
    case "combo": case "list": {
      ui = el("ui-select", { class: "ctl" },
        el("ui-select-trigger", {}, el("button", {}, el("ui-select-value"))),
        el("ui-select-content", {}, ...(c.items || []).map(it => el("ui-select-item", { value: it }, it))));
      ui.addEventListener("valuechange", e => actOn(c, "select", [e.detail.value]));
      set = c => { if (!holds(ui)) ui.value = c.value; ui.disabled = !!c.disabled; };
      break;
    }
    case "number": case "stepper": {
      if (numberOf(c.value) === null) return textCtl(c);
      const [lo, hi] = (c.range || "").split("..");
      const bound = s => (s !== undefined && s !== "" && isFinite(+s) ? s : null);
      const input = el("input");
      // a stepper has its − and + buttons, as in the game; a number is a plain field (the arrow keys still step it)
      const steps = c.kind === "stepper";
      ui = el("ui-number-input", { class: steps ? "ctl stepper" : "ctl", min: bound(lo), max: bound(hi) },
        el("ui-number-input-group", {},
          steps ? el("ui-number-input-decrement", {}, el("button", { "aria-label": "Decrease" })) : null,
          el("ui-number-input-control", {}, input),
          steps ? el("ui-number-input-increment", {}, el("button", { "aria-label": "Increase" })) : null));
      // digits as the game writes them, with no thousands separator
      ui.format = { useGrouping: false, maximumFractionDigits: 20 };
      ui.addEventListener("valuecommit", e => { if (e.detail.value != null) actOn(c, "set", [e.detail.value]); });
      set = c => { const n = numberOf(c.value); if (!holds(ui) && n !== null) ui.value = n; ui.disabled = !!c.disabled; };
      return finish(c, ui, set, input);
    }
    // a shortcut's key: its key names (RightControl+Y), set as text
    case "text": case "time": case "inline": case "key": case "slider": case "range":
      return textCtl(c);
    default: {
      if (segmentKinds.has(c.kind) && (c.items || []).length) {
        ui = el("ui-segmented-control", { class: "ctl" },
          el("ui-segmented-control-indicator"),
          ...c.items.map(it => el("ui-segmented-control-item", { value: it }, it)));
        ui.addEventListener("valuechange", e => actOn(c, "select", [e.detail.value]));
        set = c => { ui.value = c.value; ui.disabled = !!c.disabled; };
        break;
      }
      // a read-out, and any kind the page has no component for: its value
      ui = el("div", { class: "ctl val" });
      set = c => { const t = c.value == null ? "" : String(c.value); if (ui.textContent !== t) ui.textContent = t; };
    }
  }
  return finish(c, ui, set);
}

// a text field: the game gets it when it's committed (Enter, or leaving it changed)
function textCtl(c) {
  const input = el("input");
  const ui = el("ui-input", { class: "ctl" }, input);
  input.addEventListener("change", () => actOn(c, "set", [input.value]));
  // a value set through the field's api (an agent's setValue) is whole at once: the game gets it now
  ui.addEventListener("valuechange", e => { if (e.detail.reason === "imperative") actOn(c, "set", [e.detail.value]); });
  return finish(c, ui, c => {
    if (document.activeElement !== input) input.value = c.value ?? "";
    input.disabled = !!c.disabled;
    input.setAttribute("aria-invalid", c.invalid ? "true" : "false");
  }, input);
}

// what every control shares: its name for a screen reader, its tooltip, disabled, and the game's error under it
function finish(c, ui, set, named) {
  const err = el("div", { class: "err", hidden: true });
  if (c.style) ui.dataset.mj = c.style;
  // a field as wide as the game draws it, its digits on the right as the game shows them
  if (c.width && fieldKinds.has(c.kind)) { ui.style.width = c.width + "px"; ui.classList.add("sized"); }
  // a button's width in the game, its share of a row (ui-button draws no box: its button is the row's item)
  if (c.width) ui.style.setProperty("--w", c.width + "px");
  if (fieldKinds.has(c.kind) && numberOf(c.value) !== null) ui.classList.add("num");
  if (c.id === "Close") ui.classList.add("close");
  return {
    el: ui, err,
    update: c => {
      set(c);
      (named || ui).setAttribute("aria-label", c.label || iconText(c));
      ui.title = c.error || c.description || "";
      ui.classList.toggle("disabled", !!c.disabled);
      ui.classList.toggle("has-err", !!c.error);
      err.textContent = c.error || "";
      err.hidden = !c.error;
    },
  };
}

// a button with no text (an icon in the game): the close cross, else its tooltip's first word ("Edit this window": Edit)
// The game's icons (GET /icons), each a CSS image of its PNG, by index; an index never changes, so only new ones are asked for.
// An icon is a mask filled with the text colour (the theme's for its style part), as the game tints its icon image.
const icons = [];
let iconsLoading = false;
function iconEl(i) {
  const e = el("span", { class: "icon", "aria-hidden": "true" });
  e.dataset.icon = i;
  if (icons[i]) e.style.setProperty("--icon", icons[i]);
  else loadIcons();
  return e;
}
async function loadIcons() {
  if (iconsLoading || !token) return;
  iconsLoading = true;
  try {
    const r = await fetch("/icons?from=" + icons.length, { headers: { "X-Agent-Token": token }, cache: "no-store" });
    const j = await r.json();
    for (const x of j.icons || []) icons.push(`url("data:image/png;base64,${x.png}")`);
    for (const e of document.querySelectorAll(".icon[data-icon]")) {
      const u = icons[+e.dataset.icon];
      if (u && !e.style.getPropertyValue("--icon")) e.style.setProperty("--icon", u);
    }
  } catch { /* an older bridge: the buttons stay blank until it answers */ }
  iconsLoading = false;
}

function iconText(c) {
  if (c.id === "Close") return "✕";
  const d = (c.description || "").trim().split(/[\s.:,]+/)[0];
  return d || "•";
}

// Applies one answer: a window marked full (or new to the page) comes with all its controls and its layout, any other with the
// controls that changed; a window not listed is gone.
function apply(snap) {
  // a new session is a new launch of the game, perhaps with another MechJeb: load the page it serves (the token stays in the tab)
  if (session !== null && snap.session !== session) { location.reload(); return; }
  if (snap.theme != null && snap.theme !== themeShown) loadTheme(snap.theme);
  session = snap.session;
  since = snap.seq;
  const listed = new Set();
  for (const w of snap.windows || []) {
    listed.add(w.ref);
    let held = windows.get(w.ref);
    if (!held) { held = { head: w, order: [], controls: new Map(), layout: null, view: null, box: null }; windows.set(w.ref, held); }
    held.head = w;
    if (w.full || held.order.length === 0) {
      held.controls.clear();
      held.order = (w.controls || []).map(c => { held.controls.set(c.ref, c); return c.ref; });
      held.layout = w.layout || null;
      held.styles = w.styles || null;
      held.width = w.width || null;
      held.widths = w.widths || null;
      held.icons = w.icons || null;
      held.view = null;
    } else for (const c of w.controls || []) held.controls.set(c.ref, c);
  }
  for (const ref of [...windows.keys()]) if (!listed.has(ref)) { const h = windows.get(ref); if (h.box) h.box.remove(); windows.delete(ref); }
  render();
  showDialog(snap.dialog);
}

// A window drawn from its layout (the bridge's outline of it in screen order): its labels, headers, rows, grids and folds, each
// control where the game shows it. A control the layout doesn't place goes at the end; with no layout (an older bridge), one row
// per control, its label beside it.
function build(held) {
  const box = el("section", { class: "win" });
  if (held.width) box.style.width = held.width + "px";
  const title = el("span", { class: "title" });
  const head = el("div", { class: "head" }, title);
  // a headless window (shown in this page only, no view in the game): no title bar, width or widths of the game's; its own CSS
  // layout (.win.headless), and the page's buttons in its title row: back to the game's screen, and ✕
  if (held.head.headless) {
    box.classList.add("headless");
    const id = held.head.id;
    const hb = (text, tip, run) => {
      const b = el("button", { class: "hbtn headbtn", title: tip }, text);
      b.addEventListener("click", e => { e.stopPropagation(); if (id) run(id); });
      b.addEventListener("pointerdown", e => e.stopPropagation());
      return b;
    };
    head.append(hb("Game", "Show this window in the game", menu.showInGame), hb("✕", "Close", menu.close));
  }
  const body = el("div", { class: "body" });
  box.append(head, body);
  const v = { box, title, ctls: new Map() };
  const place = ref => {
    const c = held.controls.get(ref);
    if (!c || v.ctls.has(ref)) return null;
    const x = ctlOf({ ...c, style: held.styles?.[ref], width: held.widths?.[ref], icon: held.icons?.[ref] });
    v.ctls.set(ref, x);
    return x;
  };
  const nodes = (list, into) => { for (const n of list || []) { const e = node(n); if (e) into.append(e); } };
  const group = (cls, list) => {
    const g = el("div", { class: cls });
    nodes(list, g);
    if (g.childElementCount === 0) return null;
    // a row of one is that one
    if (cls === "lrow" && g.childElementCount === 1 && !g.firstElementChild.classList.contains("err")) return g.firstElementChild;
    return g;
  };
  function node(n) {
    if (typeof n === "string") {
      const x = place(n);
      if (!x) return null;
      // with the game's error, which takes a line of its own when shown (the cell is no box: the control sits in the row itself)
      return el("div", { class: "cell" }, x.el, x.err);
    }
    if (n.text != null) return el("div", { class: "txt" }, n.text);
    if (n.header != null) return el("div", { class: "hdr" }, n.header);
    if (n.rule) return el("hr");
    if (n.row) return group("lrow", n.row);
    if (n.col) return group("lcol", n.col);
    if (n.grid) {
      // as many columns as the game's cells fit, at their width there
      const g = group("lgrid", n.grid);
      const first = n.grid.find(x => typeof x === "string");
      const w = first && held.widths?.[first];
      if (g && w) g.style.gridTemplateColumns = `repeat(auto-fill, minmax(${Math.max(24, w - 4)}px, 1fr))`;
      return g;
    }
    if (n.popover) return group("popover", n.popover);
    if (n.frame) return group("frame", n.frame);
    if (n.table) return table(n);
    // a control that holds others (a split's panels, a list's rows, a table grid's cells): the control, then what it holds
    if (n.box != null) {
      // a container (a table grid, a split, a scroll or item list) is what it holds: its own value (the whole table's text, the
      // panels' sizes, the scroll position) is left out; another control (a list with rows) is drawn above them
      const c = held.controls.get(n.box);
      const container = c && ["table", "split", "scroll", "items"].includes(c.kind);
      if (container) v.ctls.set(n.box, { el: null, err: null, update() {} });
      const x = container ? null : place(n.box);
      const items = group("box-items", n.items);
      if (!x) return items;
      return items ? el("div", { class: "lcol" }, el("div", { class: "cell" }, x.el, x.err), items) : el("div", { class: "cell" }, x.el, x.err);
    }
    if (n.fold != null) {
      const x = place(n.fold);
      if (!x) return null;
      // its header: the fold's button, then what the header shows beside it (a summary read-out)
      const heads = (n.head || []).map(place).filter(Boolean).map(h => h.el);
      const top = heads.length ? el("div", { class: "lrow" }, x.el, ...heads) : x.el;
      const items = group("fold-items", n.items);
      return items ? el("div", { class: "lcol" }, top, items) : top;
    }
    if (n.bar) { for (const ref of n.bar) { const x = place(ref); if (x) head.append(x.el); } return null; }
    return null;
  }
  // a property grid: rows of cells in shared columns, as wide as their widest cell, column flex taking the rest; a row of one
  // cell spans them all
  function table(n) {
    const cols = Math.max(1, ...n.table.map(r => r.cells.length));
    const t = el("div", { class: "ltable" });
    t.style.gridTemplateColumns = Array.from({ length: cols }, (_, i) => (i === n.flex ? "minmax(min(7em, 40%), 1fr)" : "minmax(0, max-content)")).join(" ");
    // each cell at its own row and column: a row with fewer cells ends its line, as in the game
    let row = 0;
    for (const r of n.table) {
      const cells = r.cells.map(list => { const c = el("div", { class: "tcell" }); nodes(list, c); return c; });
      // a row that is a control itself (a meter's bar): in its first empty cell, as the game draws the bar between label and value
      const own = r.control != null ? place(r.control) : null;
      if (own) (cells.find(c => c.childElementCount === 0) || cells[cells.length - 1] || t).append(own.el);
      if (cells.every(c => c.childElementCount === 0)) continue;
      row++;
      cells.forEach((c, i) => { c.style.gridRow = String(row); c.style.gridColumn = cells.length === 1 ? "1 / -1" : String(i + 1); });
      t.append(...cells);
    }
    return t.childElementCount ? t : null;
  }
  if (held.layout) {
    nodes(held.layout, body);
    for (const ref of held.order) { const x = place(ref); if (x) body.append(el("div", { class: "cell" }, x.el, x.err)); }
  } else {
    for (const ref of held.order) {
      const c = held.controls.get(ref), x = place(ref);
      const wide = c.kind === "button" || c.kind === "disclosure" || !c.label;
      body.append(el("div", { class: "lrow" }, wide ? null : el("div", { class: "txt" }, c.label), x.el), x.err);
    }
  }
  return v;
}

function render() {
  const fresh = [];
  for (const [, held] of windows) {
    if (!held.view) {
      const v = build(held);
      if (held.box) { keepPlace(main, held.box, v.box); held.box.replaceWith(v.box); }
      held.box = v.box;
      held.view = v;
    }
    const v = held.view;
    v.title.textContent = held.head.title || held.head.ref;
    v.box.classList.toggle("blocked", !!held.head.blocked);
    // the game's dialog's own window (marked dialog): the alert dialog shows it
    v.box.hidden = !!held.head.dialog;
    for (const [ref, x] of v.ctls) { const c = held.controls.get(ref); if (c) x.update(c); }
    // a window new in the page goes to its kept place or the first free spot; the others stay where they are
    if (v.box.parentNode !== main) { main.append(v.box); fresh.push([v.box, held.head.id || held.head.title || held.head.ref]); }
  }
  if (fresh.length) placeWindows(main, fresh);
  else fitMain(main);
}

// The game's dialog (a confirmation, a prompt, a message), as a ui-sdk alert dialog. While it is open the game takes acts only
// from it. Its buttons come in the bridge's order: confirm, then other when there is one, then cancel.
const dialog = $("dialog");
let dialogInput = null;
dialog.addEventListener("openchange", e => {
  // Escape: the game's dialog stays until the game closes it; cancel asks it to
  if (!e.detail.value && dialogShown) { e.preventDefault(); act([{ ref: "dialog", action: "cancel" }]); }
});

function showDialog(d) {
  const key = d ? [d.label, d.description, (d.items || []).join("\u0001"), (d.actions || []).join(",")].join("|") : null;
  if (key !== dialogShown) {
    dialogShown = key;
    if (d) {
      $("dialog-title").textContent = d.label || "";
      $("dialog-message").textContent = d.description || "";
      const has = a => (d.actions || []).includes(a);
      const items = d.items || [];
      $("dialog-input").textContent = "";
      dialogInput = null;
      if (has("type")) {
        dialogInput = el("input", { "aria-label": d.label || "" });
        dialogInput.value = d.value ?? "";
        $("dialog-input").append(el("ui-input", {}, dialogInput));
      }
      const buttons = [["confirm", items[0] || "OK"]];
      if (has("other")) buttons.push(["other", items[1] || "Other"]);
      buttons.push(["cancel", items[has("other") ? 2 : 1] || "Close"]);
      $("dialog-buttons").textContent = "";
      for (const [action, text] of buttons) {
        const ui = el("ui-button", {}, el("button", {}, text));
        ui.addEventListener("action", () => {
          const steps = [];
          if (action === "confirm" && dialogInput && dialogInput.value !== (d.value ?? "")) steps.push({ ref: "dialog", action: "type", args: [dialogInput.value] });
          steps.push({ ref: "dialog", action });
          act(steps);
        });
        $("dialog-buttons").append(ui);
      }
    }
  }
  dialog.open = !!d;
}

// the game's skin, fetched again after a skin switch (the snapshot's "theme" changes)
async function loadTheme(version) {
  themeShown = version;
  try {
    const r = await fetch("/theme", { headers: { "X-Agent-Token": token }, cache: "no-store" });
    const t = await r.json();
    if (t.error) throw new Error(t.error);
    applyTheme(t);
  } catch (e) {
    themeShown = null;
  }
}

async function poll() {
  if (inFlight || !token) return;
  inFlight = true;
  try {
    const r = await fetch("/snapshot?layout=true&since=" + since, { headers: { "X-Agent-Token": token }, cache: "no-store" });
    if (r.status === 403) { stop("the token was refused"); return; }
    const j = await r.json();
    if (j.error) { status(j.error, "bad"); return; }
    status("live", "ok");
    apply(j);
    menu.poll();
  } catch (e) {
    // the game closed, a scene loading (503), or a network error: start again from a whole snapshot
    status("no game", "bad");
    since = 0;
  } finally { inFlight = false; }
}

function stop(why) {
  clearInterval(timer);
  timer = null;
  sessionStorage.removeItem("mechjeb-token");
  token = null;
  status(why, "bad");
  login.hidden = false;
}

function start() {
  clearInterval(timer);
  login.hidden = true;
  since = 0;
  menu.probe();
  poll();
  timer = setInterval(poll, POLL_MS);
}

login.addEventListener("submit", e => {
  e.preventDefault();
  token = $("token").value.trim();
  if (!token) return;
  sessionStorage.setItem("mechjeb-token", token);
  start();
});

window.addEventListener("hashchange", () => { if (tokenFromHash()) start(); });

if (token) start(); else { status("no token", "bad"); login.hidden = false; }
