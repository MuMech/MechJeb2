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
      const icon = c.icon != null ? iconEl(c.icon) : null;
      if (icon) { b.append(icon); b.classList.add("iconbtn"); }
      set = c => { ui.pressed = c.value === "true"; if (!icon) b.textContent = c.label || ""; b.disabled = !!c.disabled; };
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
    case "slider": {
      const [lo, hi] = (c.range || "").split("..").map(numberOf);
      if (numberOf(c.value) === null || lo === undefined || lo === null || hi === undefined || hi === null || !(hi > lo)) return textCtl(c);
      // a logarithmic slider's track is in decades, as the game's
      const log = !!c.log && lo > 0, to = v => (log ? Math.log10(v) : v), from = v => (log ? 10 ** v : v);
      const input = el("input", { type: "range", min: to(lo), max: to(hi), step: "any" });
      ui = el("div", { class: "ctl slider" }, input);
      // while it is dragged the game follows a few times a second, and the game's value doesn't move the knob under the pointer
      let sent = 0, held = false;
      const send = () => { sent = Date.now(); actOn(c, "set", [+from(+input.value).toPrecision(6)]); };
      input.addEventListener("pointerdown", () => { held = true; });
      for (const e of ["pointerup", "pointercancel", "blur"]) input.addEventListener(e, () => { held = false; });
      input.addEventListener("input", () => { if (Date.now() - sent > 150) send(); });
      input.addEventListener("change", send);
      set = c => {
        const v = numberOf(c.value);
        if (!held && v !== null) input.value = String(to(log ? Math.max(lo, v) : v));
        input.disabled = !!c.disabled;
      };
      return finish(c, ui, set, input);
    }
    case "meter": {
      if (c.shown == null) break;
      // its label, a bar filled to its fraction (none: not available) and its value, as the game draws it
      const label = el("span", { class: "meter-label" }), fill = el("span", { class: "meter-fill" }), shown = el("span", { class: "meter-value" });
      ui = el("div", { class: "ctl meter" }, label, el("span", { class: "meter-bar" }, fill), shown);
      set = c => {
        label.textContent = c.label || "";
        shown.textContent = c.shown || "";
        fill.style.width = Math.max(0, Math.min(1, c.fraction || 0)) * 100 + "%";
      };
      return finish(c, ui, set);
    }
    case "table": {
      ui = el("table", { class: "ctl mtable" });
      set = c => drawTable(ui, c);
      return finish(c, ui, set);
    }
    case "items": {
      // a list: a click selects its row
      ui = el("div", { class: "ctl listbox", role: "listbox" });
      let last = -1;
      set = c => {
        const items = c.items || [];
        last = itemIndex(items, c.value, last);
        listRows(ui, items, i => { last = i; actOn(c, "select", ["#" + i]); }, last);
      };
      return finish(c, ui, set);
    }
    // a shortcut's key: its key names (RightControl+Y), set as text
    case "text": case "time": case "inline": case "key": case "range":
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

// A table: its headers (the control's items), a row per line of its value, its cells split by tabs, each column on the game's side
// (align: r, l or c). mark is the row the game highlights; a row picked in the game ends with "(selected)". Only what changed is written.
function drawTable(t, c) {
  const items = c.items || [], align = c.align || "";
  const lines = c.value ? String(c.value).split("\n") : [];
  while (t.rows.length > lines.length + 1) t.deleteRow(-1);
  while (t.rows.length < lines.length + 1) t.insertRow();
  const fill = (tr, texts, tag) => {
    while (tr.cells.length > texts.length) tr.lastElementChild.remove();
    texts.forEach((s, i) => {
      let cell = tr.cells[i];
      if (!cell) tr.append(cell = document.createElement(tag));
      const side = align[i] === "l" ? "left" : align[i] === "c" ? "center" : "right";
      if (cell.dataset.side !== side) cell.dataset.side = side;
      if (cell.textContent !== s) cell.textContent = s;
    });
  };
  fill(t.rows[0], items.map(s => s.trim()), "th");
  lines.forEach((line, i) => {
    const cells = line.split("\t"), picked = cells.length > items.length && cells[cells.length - 1] === "(selected)";
    if (picked) cells.pop();
    const tr = t.rows[i + 1];
    fill(tr, cells.map(s => s.replace(/ +/g, " ")), "td");
    tr.classList.toggle("marked", picked || c.mark === i);
  });
}

// The rows of a list box, made again only when its items change; the selected one marked
function listRows(box, items, press, selected = -1) {
  const key = items.join("\u0001");
  if (box.dataset.key !== key) {
    box.dataset.key = key;
    box.replaceChildren(...items.map((it, i) => {
      const b = el("button", { type: "button", role: "option" }, it);
      b.addEventListener("click", () => press(i));
      return b;
    }));
  }
  [...box.children].forEach((b, i) => b.setAttribute("aria-selected", i === selected ? "true" : "false"));
}

// a text's or a control's tone in the game (good, warn, bad, caution, dim; none: normal)
function setTone(e, tone) {
  if (tone) { if (e.dataset.tone !== tone) e.dataset.tone = tone; } else if ("tone" in e.dataset) delete e.dataset.tone;
}

// the element a control takes its place in a row with: ui-button and ui-toggle draw no box, their button does
const itemOf = ui => (ui.localName === "ui-button" || ui.localName === "ui-toggle" ? ui.firstElementChild : ui);

// how an element sits in its row or column: w its width there, grow it takes the width left, its text's side, its text wrapped
function sit(e, look) {
  if (look.w > 0) { e.style.setProperty("--w", look.w + "px"); e.classList.add("sz"); }
  if (look.grow) e.classList.add("grow");
  if (look.align) e.dataset.side = look.align;
  if (look.wrap) e.classList.add("wraps");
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
  // its width in the game, and how it sits there (a switch, a check box and an icon button have their own size)
  const item = itemOf(ui), look = c.look || {};
  if (c.kind !== "switch" && c.kind !== "checkbox" && !item.classList.contains("iconbtn")) sit(item, { ...look, w: c.width });
  // a check box or a switch in a column wider than it: the column's room is after it
  const own = c.kind === "switch" ? 25 : 16;
  if (ui.classList.contains("tick") && c.width > own + 4) ui.style.marginInlineEnd = c.width - own + "px";
  if (fieldKinds.has(c.kind) || c.kind === "key") ui.classList.add("fieldbox");
  // the longest text a read-out is sized for keeps its width as the value changes
  // a number on the right of its field, as the game shows it
  if (fieldKinds.has(c.kind) && numberOf(c.value) !== null) ui.classList.add("num");
  if (c.id === "Close") ui.classList.add("close");
  let drawn = false;
  return {
    el: ui, err, kind: c.kind, items: c.items || null, seen: [],
    update(c) {
      // a snapshot from before the person's act leaves the value shown (the next one brings the game's answer); a control just
      // built shows it all the same, as it shows nothing yet
      if (!drawn || !olderThanAct(c.ref)) set(c);
      drawn = true;
      (named || ui).setAttribute("aria-label", c.label || iconText(c));
      ui.title = c.error || c.description || "";
      item.classList.toggle("disabled", !!c.disabled);
      item.classList.toggle("faded", !!c.faded);
      item.classList.toggle("has-err", !!c.error);
      setTone(item, c.tone);
      err.textContent = c.error || "";
      err.hidden = !c.error;
      // what its row shows of it (its label's tone, a field off with its switch)
      for (const f of this.seen) f(c);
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
      held.looks = w.looks || null;
      held.icons = w.icons || null;
      held.parts = w.parts || null;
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
  // a headless window (shown in this page only, no view in the game): as wide as what it holds (.win.headless), and the page's buttons in its title row, after its own: back to the game's screen, and ✕
  const headBtns = [];
  // a window the bridge gives no width for is as wide as what it holds too
  if (!held.width) box.classList.add("headless");
  if (held.head.headless) {
    const id = held.head.id;
    const hb = (text, tip, run) => {
      const b = el("button", { class: "hbtn headbtn", title: tip }, text);
      b.addEventListener("click", e => { e.stopPropagation(); if (id) run(id); });
      b.addEventListener("pointerdown", e => e.stopPropagation());
      return b;
    };
    headBtns.push(hb("W", "Show this window in the game", menu.showInGame), hb("✕", "Close", menu.close));
  }
  const body = el("div", { class: "body" });
  box.append(head, body);
  const v = { box, title, ctls: new Map() };
  const place = ref => {
    const c = held.controls.get(ref);
    if (!c || v.ctls.has(ref)) return null;
    // a mark on a picture (a map's icon): a button with nothing to show
    if (c.kind === "button" && !c.label && !c.description && held.icons?.[ref] == null) { skip(ref); return null; }
    const x = ctlOf({ ...c, style: held.styles?.[ref], width: held.widths?.[ref], look: held.looks?.[ref], icon: held.icons?.[ref] });
    v.ctls.set(ref, x);
    return x;
  };
  // a control known, drawn by something else or not at all
  const skip = ref => { if (held.controls.has(ref) && !v.ctls.has(ref)) v.ctls.set(ref, { el: null, err: null, update() {} }); };
  const skipAll = n => {
    if (typeof n === "string") skip(n);
    else if (Array.isArray(n)) n.forEach(skipAll);
    else if (n && typeof n === "object") Object.values(n).forEach(x => { if (typeof x === "object") skipAll(x); });
  };
  const isTick = ref => typeof ref === "string" && ["switch", "checkbox"].includes(held.controls.get(ref)?.kind);
  const nodes = (list, into) => { for (const n of list || []) { const e = node(n); if (e) into.append(e); } };
  const group = (cls, list) => {
    const g = el("div", { class: cls });
    nodes(list, g);
    if (g.childElementCount === 0) return null;
    // the text right after a switch or a check box is its label: a click on it is one on the control
    if (list && isTick(list[0]) && list[1]?.text != null && g.children[1]) labelOf(list[0], g.children[1]);
    return g;
  };
  function labelOf(ref, text) {
    const x = v.ctls.get(ref);
    if (!x || !x.el) return;
    text.classList.add("ticklabel");
    text.addEventListener("click", () => { if (!held.controls.get(ref)?.disabled) x.el.click(); });
    const own = text.dataset.tone;
    x.seen.push(c => { setTone(text, c.tone || own); text.classList.toggle("disabled", !!c.disabled); text.classList.toggle("faded", !!c.faded); if (c.description) text.title = c.description; });
  }
  // a row's or a column's place in the row it is in
  const placed = (g, n) => { if (g) { if (n.w > 0) { g.style.setProperty("--w", n.w + "px"); g.classList.add("sz"); } if (n.grow) g.classList.add("grow"); } return g; };
  function node(n) {
    if (typeof n === "string") {
      // a map is the game's picture: a note in its place
      const pc = held.controls.get(n);
      if (pc && pc.kind === "orbit") { skip(n); return el("div", { class: "picture" }, (pc.label ? pc.label + ": " : "") + "drawn in the game"); }
      const x = place(n);
      if (!x) return null;
      // with the game's error, which takes a line of its own when shown (the cell is no box: the control sits in the row itself)
      return el("div", { class: "cell" }, x.el, x.err);
    }
    if (n.text != null || n.header != null) {
      const t = n.text != null ? el("div", { class: "txt" }, n.text) : el("div", { class: "hdr" }, n.header);
      sit(t, n);
      setTone(t, n.tone);
      return t;
    }
    if (n.space) { const s = el("div", { class: "space" }); sit(s, n); return s; }
    if (n.rule) return el("hr");
    if (n.row) return placed(group(n.wrap ? "lrow flow" : "lrow", n.row), n);
    if (n.col) return placed(group("lcol", n.col), n);
    if (n.grid) {
      const g = group("lgrid", n.grid);
      const first = n.grid.find(x => typeof x === "string");
      const w = first && held.widths?.[first];
      // the game's columns, else as many as its cells fit, at their width there
      if (g && n.cols > 0) g.style.gridTemplateColumns = `repeat(${n.cols}, minmax(0, 1fr))`;
      else if (g && w) g.style.gridTemplateColumns = `repeat(auto-fill, minmax(${Math.max(24, w - 4)}px, 1fr))`;
      return g;
    }
    // what is part of a picture the page doesn't draw (a graph's axis labels)
    if (n.picture) { skipAll(n.picture); return null; }
    // what a list adds from (a registry): a click adds the row at the list's end
    if (n.sources != null) {
      const s = el("div", { class: "listbox sources", role: "listbox" });
      const list = v.ctls.get(n.sources);
      if (!list || !list.el) return null;
      list.seen.push(c => listRows(s, c.sources || [], i => actOn(c, "add", ["#" + i])));
      return s;
    }
    if (n.popover) return group("popover", n.popover);
    if (n.frame) return group("frame", n.frame);
    if (n.table) return table(n);
    // a control that holds others (a split's panels, a list's rows, a table grid's cells): the control, then what it holds
    if (n.box != null) {
      // a container (a table grid, a split, a scroll or item list) is what it holds: its own value (the whole table's text, the
      // panels' sizes, the scroll position) is left out; another control (a list with rows) is drawn above them
      const c = held.controls.get(n.box);
      // a table is drawn whole from its own headers and rows; its cells' read-outs and headers' buttons are it
      if (c && c.kind === "table" && (c.items || []).length) {
        const x = place(n.box);
        skipAll(n.items);
        return x && el("div", { class: "cell" }, x.el, x.err);
      }
      // a map is the game's picture: a note in its place, its toolbar once
      if (c && c.kind === "orbit") {
        skip(n.box);
        skipAll(n.items);
        return el("div", { class: "picture" }, (c.label ? c.label + ": " : "") + "drawn in the game");
      }
      // a list with a check box per row: its rows, a click on a row's name selects it
      if (c && c.kind === "items") {
        const names = [], rows = el("div", { class: "listbox rows" });
        skip(n.box);
        nodes(n.items, rows);
        if (!rows.childElementCount) return null;
        for (const r of rows.children) names.push([...r.children].find(e => e.classList.contains("txt")));
        names.forEach((t, i) => t?.addEventListener("click", () => actOn(c, "select", ["#" + i])));
        v.ctls.get(n.box).update = c => {
          const k = (c.items || []).indexOf(c.value);
          [...rows.children].forEach((r, i) => r.classList.toggle("marked", i === k));
        };
        return rows;
      }
      const container = c && ["split", "scroll"].includes(c.kind);
      if (container) skip(n.box);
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
    // with no column taking the rest, a meter still spans the window: an empty column does
    const spare = !(n.flex >= 0 && n.flex < cols) && n.table.some(r => r.control != null) ? " 1fr" : "";
    t.style.gridTemplateColumns = Array.from({ length: cols }, (_, i) => (i === n.flex ? "minmax(min-content, 1fr)" : "minmax(min-content, max-content)")).join(" ") + spare;
    // each cell at its own row and column: a row with fewer cells ends its line, as in the game
    let row = 0;
    for (const r of n.table) {
      // a row that is a control itself (a meter): its label, bar and value, across the columns
      const own = r.control != null ? place(r.control) : null;
      if (own) {
        own.el.style.gridRow = String(++row);
        own.el.style.gridColumn = "1 / -1";
        t.append(own.el);
        continue;
      }
      const cells = r.cells.map(list => {
        const c = el("div", { class: "tcell" });
        nodes(list, c);
        // a cell's only control or text takes the cell
        if (c.childElementCount === 1) c.classList.add("one");
        return c;
      });
      if (cells.every(c => c.childElementCount === 0)) continue;
      tick(r, cells);
      row++;
      cells.forEach((c, i) => { c.style.gridRow = String(row); c.style.gridColumn = cells.length === 1 ? "1 / -1" : String(i + 1); });
      t.append(...cells);
    }
    return t.childElementCount ? t : null;
  }
  // a property row that starts with a switch: its label is the switch's, and what it sets (the field and its unit) is dimmed while off
  function tick(r, cells) {
    const ref = r.cells[0]?.[0];
    if (!isTick(ref)) {
      // a row the game fades: its label and unit with its control
      const x = v.ctls.get(r.cells.flat().find(n => typeof n === "string"));
      if (x?.el) x.seen.push(c => { for (const e of cells) e.classList.toggle("off", !!c.faded); });
      return;
    }
    const x = v.ctls.get(ref), label = cells[1]?.querySelector(".txt");
    if (!x || !x.el) return;
    if (label) labelOf(ref, label);
    const rest = cells.slice(2);
    if (rest.length) x.seen.push(c => { for (const e of rest) e.classList.toggle("off", c.value !== "true"); });
  }
  if (held.layout) {
    nodes(held.layout, body);
    // the controls that are part of another one (a table's cells, a list's rows): drawn by it
    skipAll(held.parts);
    for (const ref of held.order) { const x = place(ref); if (x) body.append(el("div", { class: "cell" }, x.el, x.err)); }
  } else {
    for (const ref of held.order) {
      const c = held.controls.get(ref), x = place(ref);
      const wide = c.kind === "button" || c.kind === "disclosure" || !c.label;
      if (!x) continue;
      body.append(el("div", { class: "lrow" }, wide ? null : el("div", { class: "txt grow" }, c.label), x.el), x.err);
    }
  }
  head.append(...headBtns);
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
    // a window is in one place at a time: one on the game's screen isn't drawn here. Its controls are kept up to date, so it is drawn
    // at once when it is sent here (the bridge sends no whole window for that)
    if (!held.head.pageOnly) {
      if (held.box) { const old = held.box; leave(() => old.remove()); }
      held.box = held.view = held.oldView = null;
      continue;
    }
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
  $("empty").hidden = main.childElementCount > 0;
  // a headless window follows what it holds, but doesn't shrink as its values change: only a new layout makes it narrower
  for (const [, held] of windows) if (held.view && !held.width && !held.view.box.hidden) {
    const w = held.view.box.offsetWidth;
    if (w > (held.view.wide || 0)) { held.view.wide = w; held.view.box.style.setProperty("--minw", w + "px"); }
  }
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
