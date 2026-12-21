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

// a poll twice a second while the page is seen; in a hidden tab one every 5 s only, which still tells the game a page is there (a
// question asked in the page only waits for it); after a failed poll, longer and longer waits, up to 5 s
const POLL_MS = 500, HIDDEN_POLL_MS = 5000, MAX_BACKOFF_MS = 5000;
// how long a refused act's message stays, unless the next accepted act clears it first
const ACT_ERROR_MS = 6000;
const $ = id => document.getElementById(id);
const main = $("main"), conn = $("conn"), login = $("login"), actErr = $("acterr");
$("arrange").addEventListener("click", () => arrange(main));
const menu = setupMenu($("winmenu"), $("menu"), () => token);

// The token: from the URL's fragment (which the browser never sends), then kept for this tab only, and taken off the address bar.
// A URL with a new token on the open page (only its fragment changed) is no new load: hashchange takes it. A token is printable
// ASCII (a header can carry nothing else); a malformed one is refused, and the page asks for one.
let token = null;
const validToken = t => typeof t === "string" && /^[\x21-\x7e]+$/.test(t);
function tokenFromHash() {
  const m = /(?:^#|&)token=([^&]+)/.exec(location.hash);
  if (!m) return false;
  let t = null;
  try { t = decodeURIComponent(m[1]); } catch { t = null; }
  history.replaceState(null, "", location.pathname + location.search);
  if (!validToken(t)) { status("the token in the address is malformed", "bad"); return false; }
  token = t;
  sessionStorage.setItem("mechjeb-token", token);
  return true;
}
if (!tokenFromHash()) {
  const kept = sessionStorage.getItem("mechjeb-token");
  token = validToken(kept) ? kept : null;
}

// What the page holds: each window's head and its controls by ref, in the order of its last full list.
// view: the window's elements, made again (null) when its list changes; box: its element on the page.
const windows = new Map(); // ref -> { head, order: [ref], controls: Map(ref -> control), view, box }
let since = 0, session = null, timer = null, inFlight = false, dialogShown = null, themeShown = null, failures = 0, lastPageError = null;
// the polls asked for so far, and the number of the one whose snapshot is being drawn
let pollsAsked = 0, pollDrawn = 0;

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

// The last refused act, in its own place beside the status line (which the next poll rewrites): it stays until the next accepted
// act, or a few seconds
let actErrTimer = null;
function actError(text) {
  clearTimeout(actErrTimer);
  actErr.textContent = text || "";
  actErr.hidden = !text;
  if (text) actErrTimer = setTimeout(() => actError(null), ACT_ERROR_MS);
}

// Sends steps to /act; a refusal shows beside the status line. The next poll shows what the game made of it. Resolves to the number
// of the last poll asked for before the game's answer came: the snapshots of that poll and older ones may predate the act.
async function act(steps) {
  try {
    const r = await fetch("/act", {
      method: "POST", cache: "no-store",
      headers: { "Content-Type": "application/json", "X-Agent-Token": token },
      body: JSON.stringify({ steps: steps.map(s => (s.args ? { ...s, args: s.args.map(String) } : s)) }),
    });
    if (r.status === 403) { stop("the token was refused"); return pollsAsked; }
    const j = await r.json();
    actError(j.error ? j.error.message || String(j.error) : null);
  } catch (e) {
    actError("the act did not reach the game");
  }
  const answered = pollsAsked;
  poll();
  return answered;
}

// The controls acted on, by ref: a snapshot asked for before the game answered the control's act (one already on its way when the
// person picked an item, or typed and left a field) shows the value from before it, so it doesn't write over what the person did;
// the next one does. { waiting: acts not answered yet, upTo: the last poll asked for before the last answer }
const acted = new Map();
const actOn = (c, action, args) => {
  const a = acted.get(c.ref) || { waiting: 0, upTo: 0 };
  acted.set(c.ref, a);
  a.waiting++;
  return act([{ ref: c.ref, action, args }]).then(n => { a.waiting--; a.upTo = Math.max(a.upTo, n); });
};
function olderThanAct(ref) {
  const a = acted.get(ref);
  if (!a) return false;
  if (a.waiting > 0 || pollDrawn <= a.upTo) return true;
  acted.delete(ref);
  return false;
}

// "grid" is listed by the bridge with no items (a selection grid's entries aren't named): drawn as its value until it has some
const segmentKinds = new Set(["choice", "tabs", "cycle", "switch3", "grid"]);
const fieldKinds = new Set(["number", "stepper", "text", "time", "inline"]);
const numberOf = v => (v != null && v !== "" && isFinite(+v) ? +v : null);
const holds = e => e.contains(document.activeElement);
// a window's box leaving the page, replaced by its rebuild (render) or with its window gone (apply): the fields that leave with it
// commit nothing (blur and the browser's change fire on the way out)
let leaving = false;
function leave(run) {
  leaving = true;
  try { run(); } finally { leaving = false; }
}
const sameItems = (a, b) => (a || []).length === (b || []).length && (a || []).every((x, i) => x === b[i]);

// An item is chosen by its index ("#n"), never by its text: two items may share one (two vessels of one name). The index shown
// is the one last chosen while it still has the game's value, else the first item with that value.
function itemIndex(items, value, last) {
  if (last >= 0 && last < items.length && items[last] === value) return last;
  return items.indexOf(value);
}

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
      const items = c.items || [];
      let last = -1;
      ui = el("ui-select", { class: "ctl" },
        el("ui-select-trigger", {}, el("button", {}, el("ui-select-value"))),
        el("ui-select-content", {}, ...items.map((it, i) => el("ui-select-item", { value: String(i) }, it))));
      // picked: a pick was sent; from then on the game's value (the pick, or what it kept when it refused it) shows even while the
      // select keeps the focus, until its list is opened again
      let picked = false;
      ui.addEventListener("valuechange", e => { last = +e.detail.value; picked = true; actOn(c, "select", ["#" + e.detail.value]); });
      set = c => {
        if (ui.open) picked = false;
        else if (picked || !holds(ui)) {
          last = itemIndex(items, c.value, last);
          const v = last >= 0 ? String(last) : null;
          if (ui.value !== v) ui.value = v;
        }
        ui.disabled = !!c.disabled;
      };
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
      // committed: the game's answer (its value, perhaps clamped) is shown even while the field keeps the focus, until typed in again
      // typed (data-typed on the input): typed in since its last commit, as text put back after a rebuild is (restoreInput)
      let committed = false;
      input.addEventListener("input", () => { committed = false; input.dataset.typed = ""; });
      ui.addEventListener("valuecommit", e => {
        // taken out of the page: by a rebuild its text goes to the new field (restoreInput); with its window, nowhere
        if (leaving) return;
        delete input.dataset.typed;
        if (e.detail.value != null) { committed = true; actOn(c, "set", [e.detail.value]); }
      });
      // disabled only when it changes: the component writes its value's text back into the field when a prop is set
      set = c => {
        const n = numberOf(c.value);
        if ((committed || !holds(ui)) && n !== null && ui.value !== n) ui.value = n;
        if (ui.disabled !== !!c.disabled) ui.disabled = !!c.disabled;
      };
      return finish(c, ui, set, input);
    }
    case "cycle": {
      // an arrow selector: [<] its value [>], each arrow the game's previous and next
      if ((c.items || []).length) break;
      const prev = el("button", { "aria-label": "Previous" }, "◂"), next = el("button", { "aria-label": "Next" }, "▸");
      const val = el("span", { class: "cycle-val" });
      ui = el("div", { class: "ctl cycle" }, el("ui-button", { class: "btn" }, prev), val, el("ui-button", { class: "btn" }, next));
      prev.addEventListener("click", () => actOn(c, "previous"));
      next.addEventListener("click", () => actOn(c, "next"));
      set = c => {
        const t = c.value == null ? "" : String(c.value);
        if (val.textContent !== t) val.textContent = t;
        prev.disabled = next.disabled = !!c.disabled;
      };
      return finish(c, ui, set);
    }
    case "toggles": {
      // a multi-select: each item a toggle, on when the game lists it in its value; a press turns that item over (select #n)
      const items = c.items || [];
      if (!items.length) break;
      const bs = items.map((it, i) => {
        const b = el("button");
        b.textContent = it;
        const t = el("ui-toggle", { class: "chip" }, b);
        t.addEventListener("pressedchange", () => actOn(c, "select", ["#" + i]));
        return t;
      });
      ui = el("div", { class: "ctl toggles" }, ...bs);
      set = c => {
        const on = new Set(String(c.value || "").split(", "));
        bs.forEach((t, i) => { t.pressed = on.has(items[i]); t.firstElementChild.disabled = !!c.disabled; });
      };
      return finish(c, ui, set);
    }
    // a shortcut's key: its key names (RightControl+Y), set as text
    case "text": case "time": case "inline": case "key": case "slider": case "range":
      return textCtl(c);
  }
  if (!ui) {
    if (segmentKinds.has(c.kind) && (c.items || []).length) {
      const items = c.items;
      let last = -1;
      ui = el("ui-segmented-control", { class: "ctl" },
        el("ui-segmented-control-indicator"),
        ...items.map((it, i) => el("ui-segmented-control-item", { value: String(i) }, it)));
      ui.addEventListener("valuechange", e => { last = +e.detail.value; actOn(c, "select", ["#" + e.detail.value]); });
      set = c => { last = itemIndex(items, c.value, last); ui.value = last >= 0 ? String(last) : null; ui.disabled = !!c.disabled; };
    } else {
      // a read-out, and any kind the page has no component for: its value
      ui = el("div", { class: "ctl val" });
      set = c => { const t = c.value == null ? "" : String(c.value); if (ui.textContent !== t) ui.textContent = t; };
    }
  }
  return finish(c, ui, set);
}

// a text field: the game gets it when it's committed (Enter, or leaving it typed in and different from the game's value); from
// then on the game's value (perhaps clamped or reformatted) shows even while the field keeps the focus, until it is typed in again.
// typed is the field's own mark (an input event, also the one restoreInput sends for text put back after a rebuild, which the
// browser's change event would not count)
function textCtl(c) {
  const input = el("input");
  const ui = el("ui-input", { class: "ctl" }, input);
  let committed = false, typed = false, game = c.value ?? "";
  input.addEventListener("input", () => { committed = false; typed = true; input.dataset.typed = ""; });
  const commit = () => {
    if (!typed) return;
    typed = false;
    delete input.dataset.typed;
    if (input.value === game) return;
    committed = true;
    actOn(c, "set", [input.value]);
  };
  input.addEventListener("keydown", e => { if (e.key === "Enter" && !e.isComposing) commit(); });
  input.addEventListener("blur", () => { if (!leaving) commit(); });
  // a value set through the field's api (an agent's setValue) is whole at once: the game gets it now
  ui.addEventListener("valuechange", e => { if (e.detail.reason === "imperative") actOn(c, "set", [e.detail.value]); });
  return finish(c, ui, c => {
    const v = game = c.value ?? "";
    if ((committed || document.activeElement !== input) && input.value !== v) input.value = v;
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
  let drawn = false;
  return {
    el: ui, err, kind: c.kind, items: c.items || null,
    update: c => {
      // a snapshot from before the person's act leaves the value shown (the next one brings the game's answer); a control just
      // built shows it all the same, as it shows nothing yet
      if (!drawn || !olderThanAct(c.ref)) set(c);
      drawn = true;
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
// An icon is a mask filled with the text colour (the theme's for its style part), as the game tints its icon image. A failed
// fetch is tried again a few seconds later, at a poll.
const icons = [];
let iconsLoading = false, iconsWanted = false, iconsRetryAt = 0;
function iconEl(i) {
  const e = el("span", { class: "icon", "aria-hidden": "true" });
  e.dataset.icon = i;
  if (icons[i]) e.style.setProperty("--icon", icons[i]);
  else { iconsWanted = true; loadIcons(); }
  return e;
}
async function loadIcons() {
  if (iconsLoading || !token || Date.now() < iconsRetryAt) return;
  iconsLoading = true;
  try {
    const r = await fetch("/icons?from=" + icons.length, { headers: { "X-Agent-Token": token }, cache: "no-store" });
    if (!r.ok) throw new Error("icons: " + r.status);
    const j = await r.json();
    if (j.error) throw new Error(String(j.error.message || j.error));
    for (const x of j.icons || []) icons.push(`url("data:image/png;base64,${x.png}")`);
    iconsWanted = false;
    for (const e of document.querySelectorAll(".icon[data-icon]")) {
      const u = icons[+e.dataset.icon];
      if (!u) iconsWanted = true;
      else if (!e.style.getPropertyValue("--icon")) e.style.setProperty("--icon", u);
    }
  } catch {
    // the game busy or an older bridge: the buttons stay blank, and a later poll asks again
    iconsRetryAt = Date.now() + 5000;
  }
  iconsLoading = false;
}

function iconText(c) {
  if (c.id === "Close") return "✕";
  const d = (c.description || "").trim().split(/[\s.:,]+/)[0];
  return d || "•";
}

// Applies one answer: a window marked full (or new to the page) comes with all its controls and its layout, any other with the
// controls that changed; a window not listed is gone. A control whose kind or items changed is drawn again (with its window).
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
    if (!held) { held = { head: w, order: [], controls: new Map(), layout: null, view: null, box: null, listed: false }; windows.set(w.ref, held); }
    held.head = w;
    // listed: its first whole list came (a window with no control has an empty one, and isn't drawn again at each poll)
    if (w.full || !held.listed) {
      held.listed = true;
      held.controls.clear();
      held.order = (w.controls || []).map(c => { held.controls.set(c.ref, c); return c.ref; });
      held.layout = w.layout || null;
      held.styles = w.styles || null;
      held.width = w.width || null;
      held.widths = w.widths || null;
      held.icons = w.icons || null;
      held.view = null;
    } else for (const c of w.controls || []) {
      held.controls.set(c.ref, c);
      // its items (landing sites after a body change, the targets) or its kind changed: what was drawn for it is out of date
      const x = held.view?.ctls.get(c.ref);
      if (x && x.el && (x.kind !== c.kind || !sameItems(x.items, c.items))) held.view = null;
    }
  }
  for (const ref of [...windows.keys()]) if (!listed.has(ref)) { const h = windows.get(ref); if (h.box) leave(() => h.box.remove()); windows.delete(ref); }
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

// What a person is doing in a window drawn again (it came whole: a row appeared, a fold opened): the control that has the focus,
// by its ref, with the text typed in it and its selection, and whether its list is open. Put back on the same ref in the new view.
function heldInput(view) {
  const a = document.activeElement;
  if (!view || !a || !view.box.contains(a)) return null;
  for (const [ref, x] of view.ctls) {
    if (!x.el || !x.el.contains(a)) continue;
    const field = a.tagName === "INPUT" ? a : null;
    return {
      ref, inField: !!field, path: field ? null : [...x.el.querySelectorAll("button, input")].indexOf(a),
      typed: field ? "typed" in field.dataset : false,
      text: field?.value, start: field?.selectionStart, end: field?.selectionEnd, open: x.el.open === true,
    };
  }
  return null;
}
// Text the person typed goes back as typed: an input event marks the new field typed in, so Enter or leaving it sends it as it
// would have before the rebuild. A field only focused keeps the game's value, which may be newer.
function restoreInput(view, h) {
  const x = h && view.ctls.get(h.ref);
  if (!x || !x.el) return;
  if (h.inField) {
    const field = x.el.querySelector("input");
    if (!field) return;
    field.focus();
    // a new ui-sdk field binds its input once it is in the page, after this, and writes the game's value into it then: the text
    // goes back after that
    if (h.typed) queueMicrotask(() => {
      if (document.activeElement !== field) return;
      field.value = h.text;
      field.dispatchEvent(new Event("input", { bubbles: true }));
      try { field.setSelectionRange(h.start, h.end); } catch { /* a number input has no selection */ }
    });
    try { field.setSelectionRange(h.start, h.end); } catch { /* a number input has no selection */ }
  } else {
    const t = [...x.el.querySelectorAll("button, input")][h.path];
    if (t) t.focus();
  }
  if (h.open && "open" in x.el) x.el.open = true;
}

function render() {
  const fresh = [];
  for (const [, held] of windows) {
    if (!held.view) {
      const keep = heldInput(held.box && held.oldView);
      const v = build(held);
      if (held.box) {
        // the focused field leaves the page here (blur and the browser's change come first): its text goes to the new field, not to the game
        const old = held.box;
        leave(() => old.replaceWith(v.box));
        // after the new box is in the page: a drag going on captures the pointer on its head
        keepPlace(main, old, v.box);
      }
      held.box = v.box;
      held.view = held.oldView = v;
      // its controls take the game's values first, then the person's text goes back over the focused one
      for (const [ref, x] of v.ctls) { const c = held.controls.get(ref); if (c) x.update(c); }
      if (keep) restoreInput(v, keep);
    }
    const v = held.view;
    v.title.textContent = held.head.title || held.head.ref;
    v.box.classList.toggle("blocked", !!held.head.blocked);
    // the game's dialog's own window (marked dialog): the alert dialog shows it
    v.box.hidden = !!held.head.dialog;
    for (const [ref, x] of v.ctls) { const c = held.controls.get(ref); if (c) x.update(c); }
    // a window new in the page goes to its kept place or the first free spot; the others stay where they are. Its place is kept
    // by its module (id), else its title; a window with neither is placed but not remembered
    if (v.box.parentNode !== main) { main.append(v.box); fresh.push([v.box, held.head.id || held.head.title || null]); }
  }
  if (fresh.length) placeWindows(main, fresh);
  else fitMain(main);
}

// The game's dialog (a confirmation, a prompt, a message), as a ui-sdk alert dialog. While it is open the game takes acts only
// from it. Its buttons come in the bridge's order: confirm, then other when there is one, then cancel. Each step names the dialog
// by its id (one per dialog): a second click, or one sent after the dialog was answered, can't answer the next dialog in the queue,
// which the game refuses. A click turns the buttons off until the next snapshot is drawn.
const dialog = $("dialog");
let dialogInput = null, dialogNow = null;
const dialogStep = (d, action, args) => (d && d.id ? { id: d.id, action, args } : { ref: "dialog", action, args });
dialog.addEventListener("openchange", e => {
  // Escape: the game's dialog stays until the game closes it; cancel asks it to
  if (!e.detail.value && dialogShown) { e.preventDefault(); act([dialogStep(dialogNow, "cancel")]); }
});

function dialogButtons(on) {
  for (const b of $("dialog-buttons").querySelectorAll("button")) b.disabled = !on;
}

function showDialog(d) {
  const key = d ? [d.id, d.label, d.description, (d.items || []).join("\u0001"), (d.actions || []).join(",")].join("|") : null;
  dialogNow = d || null;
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
        const b = el("button", {}, text);
        const ui = el("ui-button", {}, b);
        ui.addEventListener("action", () => {
          if (b.disabled) return;
          dialogButtons(false);
          const steps = [];
          if (action === "confirm" && dialogInput && dialogInput.value !== (d.value ?? "")) steps.push(dialogStep(d, "type", [dialogInput.value]));
          steps.push(dialogStep(d, action));
          act(steps);
        });
        $("dialog-buttons").append(ui);
      }
    }
  } else if (d) dialogButtons(true);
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

// The game's answer, then the page's drawing of it, each failing on its own: a game that doesn't answer is "no game" (and the next
// poll asks for everything again); a fault in the page's own drawing is "page error", logged once in the console, and the polls go on.
async function poll() {
  if (inFlight || !token) return;
  inFlight = true;
  const asked = ++pollsAsked;
  let j = null;
  try {
    // every request tells the game a client is still there (a question asked in the page only waits for one)
    const r = await fetch("/snapshot?layout=true&since=" + since, { headers: { "X-Agent-Token": token }, cache: "no-store" });
    if (r.status === 403) { inFlight = false; stop("the token was refused"); return; }
    j = await r.json();
  } catch (e) {
    // the game closed, a scene loading (503), or a network error: start again from a whole snapshot
    status("no game", "bad");
    since = 0;
    failures++;
    inFlight = false;
    return;
  }
  try {
    if (j.error) { status(String(j.error.message || j.error), "bad"); failures++; return; }
    failures = 0;
    pollDrawn = asked;
    apply(j);
    status("live", "ok");
    lastPageError = null;
    menu.poll();
    if (iconsWanted) loadIcons();
  } catch (e) {
    const what = String(e && e.message || e);
    if (what !== lastPageError) { lastPageError = what; console.error("MechJeb page: drawing the snapshot failed", e); }
    status("page error: " + what, "bad");
  } finally { inFlight = false; }
}

// the next poll: soon while the tab is seen, every few seconds while it is hidden, later after each failure
function schedule() {
  clearTimeout(timer);
  if (!token) { timer = null; return; }
  const wait = document.hidden ? HIDDEN_POLL_MS : failures ? Math.min(MAX_BACKOFF_MS, POLL_MS * 2 ** failures) : POLL_MS;
  timer = setTimeout(async () => { await poll(); schedule(); }, wait);
}
document.addEventListener("visibilitychange", () => { if (!document.hidden && token) { poll(); schedule(); } });

function stop(why) {
  clearTimeout(timer);
  timer = null;
  sessionStorage.removeItem("mechjeb-token");
  token = null;
  status(why, "bad");
  login.hidden = false;
}

function start() {
  login.hidden = true;
  since = 0;
  failures = 0;
  menu.probe();
  poll();
  schedule();
}

login.addEventListener("submit", e => {
  e.preventDefault();
  const t = $("token").value.trim();
  if (!validToken(t)) { status(t ? "the token is malformed" : "no token", "bad"); return; }
  token = t;
  sessionStorage.setItem("mechjeb-token", token);
  start();
});

window.addEventListener("hashchange", () => { if (tokenFromHash()) start(); });

if (token) start(); else { if (!conn.textContent.startsWith("the token")) status("no token", "bad"); login.hidden = false; }
