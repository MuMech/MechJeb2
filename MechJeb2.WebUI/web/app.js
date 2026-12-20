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

const POLL_MS = 500;
const $ = id => document.getElementById(id);
const main = $("main"), conn = $("conn"), login = $("login");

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
let since = 0, session = null, timer = null, inFlight = false, dialogShown = null;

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
const numberOf = v => (v != null && v !== "" && isFinite(+v) ? +v : null);
const holds = e => e.contains(document.activeElement);

// One row per control, drawn with a ui-sdk component; its update(c) writes the game's value without an event.
function rowOf(c) {
  const row = el("div", { class: "row" });
  const lab = el("div", { class: "lab" });
  const err = el("div", { class: "err", hidden: true });
  let set = () => {};
  switch (c.kind) {
    case "button": {
      row.classList.add("wide");
      const b = el("button");
      const ui = el("ui-button", {}, b);
      ui.addEventListener("action", () => actOn(c, "press"));
      row.append(ui);
      set = c => { b.textContent = c.label || "(icon)"; b.disabled = !!c.disabled; };
      break;
    }
    case "switch": case "checkbox": case "chip": {
      const tag = c.kind === "switch" ? "ui-switch" : "ui-checkbox";
      const ui = el(tag, {}, el(tag === "ui-switch" ? "ui-switch-thumb" : "ui-checkbox-indicator", { "aria-hidden": "true" }));
      ui.addEventListener("checkedchange", e => actOn(c, "set", [e.detail.value]));
      row.append(lab, ui);
      set = c => { ui.checked = c.value === "true"; ui.disabled = !!c.disabled; ui.setAttribute("aria-label", c.label || ""); };
      break;
    }
    case "disclosure": {
      row.classList.add("wide");
      const b = el("button");
      const ui = el("ui-toggle", {}, b);
      ui.addEventListener("pressedchange", () => actOn(c, "toggle"));
      row.append(ui);
      set = c => { ui.pressed = c.value === "open"; b.textContent = (c.value === "open" ? "▾ " : "▸ ") + (c.label || ""); };
      break;
    }
    case "combo": case "list": {
      const ui = el("ui-select", { "aria-label": c.label || "" },
        el("ui-select-trigger", {}, el("button", {}, el("ui-select-value"))),
        el("ui-select-content", {}, ...(c.items || []).map(it => el("ui-select-item", { value: it }, it))));
      ui.addEventListener("valuechange", e => actOn(c, "select", [e.detail.value]));
      row.append(lab, ui);
      set = c => { if (!holds(ui)) ui.value = c.value; ui.disabled = !!c.disabled; };
      break;
    }
    case "number": case "stepper": {
      if (numberOf(c.value) === null) return textRow(c, row, lab, err);
      const [lo, hi] = (c.range || "").split("..");
      const bound = s => (s !== undefined && s !== "" && isFinite(+s) ? s : null);
      const ui = el("ui-number-input", { min: bound(lo), max: bound(hi) },
        el("ui-number-input-group", {},
          el("ui-number-input-decrement", {}, el("button", { "aria-label": "Decrease" })),
          el("ui-number-input-control", {}, el("input", { "aria-label": c.label || "" })),
          el("ui-number-input-increment", {}, el("button", { "aria-label": "Increase" }))));
      ui.addEventListener("valuecommit", e => { if (e.detail.value != null) actOn(c, "set", [e.detail.value]); });
      row.append(lab, ui);
      set = c => { const n = numberOf(c.value); if (!holds(ui) && n !== null) ui.value = n; ui.disabled = !!c.disabled; };
      break;
    }
    case "text": case "time": case "inline": case "slider": case "range":
      return textRow(c, row, lab, err);
    default: {
      if (segmentKinds.has(c.kind) && (c.items || []).length) {
        const ui = el("ui-segmented-control", { "aria-label": c.label || "" },
          el("ui-segmented-control-indicator"),
          ...c.items.map(it => el("ui-segmented-control-item", { value: it }, it)));
        ui.addEventListener("valuechange", e => actOn(c, "select", [e.detail.value]));
        row.append(lab, ui);
        set = c => { ui.value = c.value; ui.disabled = !!c.disabled; };
        break;
      }
      // a read-out, and any kind the page has no component for: its value
      const v = el("div", { class: "val" });
      row.append(lab, v);
      set = c => { const t = c.value == null ? "" : String(c.value); if (v.textContent !== t) v.textContent = t; };
    }
  }
  row.append(err);
  return { row, update: c => { set(c); common(c, row, lab, err); } };
}

// a text field: the game gets it when it's committed (Enter, or leaving it changed)
function textRow(c, row, lab, err) {
  const input = el("input", { "aria-label": c.label || "" });
  input.addEventListener("change", () => actOn(c, "set", [input.value]));
  row.append(lab, el("ui-input", {}, input), err);
  return {
    row,
    update: c => {
      if (document.activeElement !== input) input.value = c.value ?? "";
      input.disabled = !!c.disabled;
      input.setAttribute("aria-invalid", c.invalid ? "true" : "false");
      common(c, row, lab, err);
    },
  };
}

function common(c, row, lab, err) {
  lab.textContent = c.label || c.kind;
  row.title = c.description || "";
  row.classList.toggle("disabled", !!c.disabled);
  err.textContent = c.error || "";
  err.hidden = !c.error;
}

// Applies one answer: a window marked full (or new to the page) comes with all its controls, any other with the ones that changed;
// a window not listed is gone.
function apply(snap) {
  // a new session is a new launch of the game, perhaps with another MechJeb: load the page it serves (the token stays in the tab)
  if (session !== null && snap.session !== session) { location.reload(); return; }
  session = snap.session;
  since = snap.seq;
  const listed = new Set();
  for (const w of snap.windows || []) {
    listed.add(w.ref);
    let held = windows.get(w.ref);
    if (!held) { held = { head: w, order: [], controls: new Map(), view: null, box: null }; windows.set(w.ref, held); }
    held.head = w;
    if (w.full || held.order.length === 0) {
      held.controls.clear();
      held.order = (w.controls || []).map(c => { held.controls.set(c.ref, c); return c.ref; });
      held.view = null;
    } else for (const c of w.controls || []) held.controls.set(c.ref, c);
  }
  for (const ref of [...windows.keys()]) if (!listed.has(ref)) { const h = windows.get(ref); if (h.box) h.box.remove(); windows.delete(ref); }
  render();
  showDialog(snap.dialog);
}

function render() {
  let i = 0;
  for (const [, held] of windows) {
    if (!held.view) {
      const box = el("section", { class: "win" }), h = el("h2"), rows = el("div", { class: "rows" });
      box.append(h, rows);
      held.view = { box, h, rows: new Map() };
      for (const ref of held.order) { const r = rowOf(held.controls.get(ref)); held.view.rows.set(ref, r); rows.append(r.row); }
      if (held.box) held.box.replaceWith(box);
      held.box = box;
    }
    const v = held.view;
    v.h.textContent = held.head.title || held.head.ref;
    v.box.classList.toggle("blocked", !!held.head.blocked);
    // the game's dialog's own window (marked dialog): the alert dialog shows it
    v.box.hidden = !!held.head.dialog;
    for (const ref of held.order) v.rows.get(ref).update(held.controls.get(ref));
    if (main.children[i] !== v.box) main.insertBefore(v.box, main.children[i] || null);
    i++;
  }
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

async function poll() {
  if (inFlight || !token) return;
  inFlight = true;
  try {
    const r = await fetch("/snapshot?since=" + since, { headers: { "X-Agent-Token": token }, cache: "no-store" });
    if (r.status === 403) { stop("the token was refused"); return; }
    const j = await r.json();
    if (j.error) { status(j.error, "bad"); return; }
    status("live", "ok");
    apply(j);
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
