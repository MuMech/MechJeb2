// MechJeb's windows, read-only, from the agent bridge's diff snapshot (GET /snapshot?since=n). Served by MechJeb2.WebUI.dll.
"use strict";

const POLL_MS = 500;
const main = document.getElementById("main");
const conn = document.getElementById("conn");
const dialogEl = document.getElementById("dialog");
const login = document.getElementById("login");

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
let since = 0, session = null, timer = null, inFlight = false;

const el = (tag, cls, text) => {
  const e = document.createElement(tag);
  if (cls) e.className = cls;
  if (text != null) e.textContent = text;
  return e;
};

function status(text, cls) {
  conn.textContent = text;
  conn.className = "stat " + (cls || "");
}

// Applies one answer: a window marked full (or new to the page) comes with all its controls, any other with the ones that changed;
// a window not listed is gone.
function apply(snap) {
  if (snap.session !== session) { session = snap.session; windows.clear(); main.textContent = ""; }
  since = snap.seq;
  const listed = new Set();
  for (const w of snap.windows || []) {
    listed.add(w.ref);
    let held = windows.get(w.ref);
    if (!held) { held = { head: w, order: [], controls: new Map(), view: null }; windows.set(w.ref, held); }
    held.head = w;
    if (w.full || held.order.length === 0) {
      held.controls.clear();
      held.order = (w.controls || []).map(c => { held.controls.set(c.ref, c); return c.ref; });
      held.view = null;
    } else for (const c of w.controls || []) held.controls.set(c.ref, c);
  }
  for (const ref of [...windows.keys()]) if (!listed.has(ref)) { const h = windows.get(ref); if (h.box) h.box.remove(); windows.delete(ref); }
  render(snap);
}

function valueText(c) {
  switch (c.kind) {
    case "button": return null;
    case "switch": case "checkbox": case "chip": return c.value === "true" ? "on" : "off";
    default: return c.value == null ? "" : String(c.value);
  }
}

function rowOf(c) {
  const row = el("div", "row");
  const r = { row, lab: null, val: null, err: el("div", "err") };
  if (c.kind === "button") {
    row.classList.add("wide");
    r.val = el("div", "btn");
  } else if (c.kind === "disclosure") {
    row.classList.add("wide");
    r.val = el("div", "disc");
  } else {
    r.lab = el("div", "lab");
    r.val = el("div", "val");
    row.append(r.lab);
  }
  row.append(r.val, r.err);
  return r;
}

function update(r, c) {
  r.row.classList.toggle("disabled", !!c.disabled);
  r.row.title = c.description || "";
  if (c.kind === "button") {
    r.val.textContent = c.label || "(icon)";
    r.val.classList.toggle("busy", !!c.busy);
  } else if (c.kind === "disclosure") {
    r.val.textContent = (c.value === "open" ? "▾ " : "▸ ") + (c.label || "");
  } else {
    r.lab.textContent = c.label || c.kind;
    const v = valueText(c);
    if (r.val.textContent !== v) r.val.textContent = v;
    r.val.classList.toggle("invalid", !!c.invalid);
  }
  r.err.textContent = c.error || "";
  r.err.hidden = !c.error;
}

function render(snap) {
  let i = 0;
  for (const [, held] of windows) {
    if (!held.view) {
      const old = held.box;
      const box = el("section", "win"), h = el("h2"), rows = el("div", "rows");
      box.append(h, rows);
      held.view = { box, h, rows: new Map() };
      for (const ref of held.order) { const r = rowOf(held.controls.get(ref)); held.view.rows.set(ref, r); rows.append(r.row); }
      if (old) old.replaceWith(box);
      held.box = box;
    }
    const v = held.view;
    v.h.textContent = held.head.title || held.head.ref;
    v.box.classList.toggle("blocked", !!held.head.blocked);
    for (const ref of held.order) update(v.rows.get(ref), held.controls.get(ref));
    if (main.children[i] !== v.box) main.insertBefore(v.box, main.children[i] || null);
    i++;
  }
  dialogEl.hidden = !snap.dialog;
  if (snap.dialog) dialogEl.textContent = "dialog: " + (snap.dialog.label || "");
}

async function poll() {
  if (inFlight || !token) return;
  inFlight = true;
  try {
    const r = await fetch("/snapshot?since=" + since, { headers: { "X-Agent-Token": token }, cache: "no-store" });
    const j = await r.json();
    if (r.status === 403) { stop("the token was refused"); return; }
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
  token = document.getElementById("token").value.trim();
  if (!token) return;
  sessionStorage.setItem("mechjeb-token", token);
  start();
});

window.addEventListener("hashchange", () => { if (tokenFromHash()) start(); });

if (token) start(); else { status("no token", "bad"); login.hidden = false; }
