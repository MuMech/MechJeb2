// A mock of MechJeb's agent bridge for the WebUI page's tests: serves web/ and fake /snapshot, /act, /theme, /icons, /windows
// routes in the bridge's JSON shapes (UiAgent.cs, WebMenu.cs). Each test starts its own (port 0), sets its windows, and changes
// them while the page polls: a control's value or items (a diff), a control added or removed (the window comes "full"), a dialog
// queue, the game down (503), a snapshot the page can't draw, or one held on its way.
// cli.mjs runs one by hand for looking at the page in a browser.
import http from "node:http";
import fs from "node:fs";
import path from "node:path";

const types = { ".html": "text/html", ".js": "text/javascript", ".css": "text/css", ".png": "image/png", ".json": "application/json" };
const API = ["/snapshot", "/act", "/theme", "/icons", "/windows", "/windows/open", "/windows/webonly"];

// a 1x1 white PNG, the one icon /icons serves
export const PNG_1PX = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mP8/x8AAwMCAO+ip1sAAAAASUVORK5CYII=";

/** A control as the bridge lists it. */
export const ctl = (ref, kind, label, value, extra = {}) => ({ ref, kind, label, value, actions: [], ...extra });

/**
 * A window as the bridge lists it, shown in the page (pageOnly: false: on the game's screen), laid out one row per control (its label,
 * then it), unless a layout is given.
 */
export const win = (ref, title, controls, extra = {}) => ({ ref, title, module: title + "Win", id: title + "Win", pageOnly: true, controls, ...extra });

/** The test window most tests use: one of each kind the page draws. */
export function testWindow() {
  return win("w1", "Test", [
    ctl("w1.c1", "combo", "Target", "Kerbal X", { items: ["Kerbal X", "Kerbal X", "Station"], actions: ["select"] }),
    ctl("w1.c2", "text", "Name", "abc", { actions: ["set"], maxLength: 6 }),
    ctl("w1.c3", "cycle", "Mode", "Prograde", { actions: ["next", "previous"], cycle: ["Prograde", "Retrograde", "Normal"] }),
    ctl("w1.c4", "button", "Refuse", null, { actions: ["press"], refuse: "Refuse: the game refuses this on purpose" }),
    ctl("w1.c5", "combo", "Site", "KSC", { items: ["KSC", "Island"], actions: ["select"] }),
    ctl("w1.c6", "toggles", "Parts", "A, C", { items: ["A", "B", "C"], actions: ["select", "set"] }),
    ctl("w1.c7", "number", "Altitude", "50", { range: "0..100", actions: ["set"] }),
    ctl("w1.c8", "button", "Go", null, { actions: ["press"] }),
  ]);
}

// the fields the page never sees
// (maxLength, clamp: how the game clamps a set; cycle: an arrow selector's values; refuse: the message the game refuses with)
const PRIVATE = new Set(["changedAt", "maxLength", "clamp", "cycle", "refuse", "onPress"]);

/**
 * Starts a mock bridge serving `root` (the page's web/ folder) under `prefix` ("" serves it at /, "/ui" as MechJeb does).
 * Resolves to the bridge: its url (the page's, with the prefix's slash), its state (windows, dialogs, down…), the acts and polls
 * it received, and the changes a test makes while the page polls.
 */
export async function createBridge({ root, token = "test", prefix = "", windows = [testWindow()], host = "127.0.0.1", port = 0 } = {}) {
  root = path.resolve(root);
  let seq = 0;
  let held = null; // holdNextSnapshot's gate
  const b = {
    token, prefix,
    session: "mock-" + Date.now() + "-" + Math.random().toString(36).slice(2),
    windows: [],
    dialogs: [], // the queue, the first shown: { id, label, description, items, actions, value }
    acts: [], // every step /act received, in order
    polls: [], // every /snapshot: { at (ms), since }
    actBodies: [], // every /act request's steps, as one list per request
    down: false, // true: /snapshot answers 503, as the bridge does while a scene loads; "network": the connection drops (no game)
    theme: null, // the snapshot's theme version; /theme answers an error (no theme in the mock)
    iconsFail: 0, // the next n /icons requests answer 503
    iconRequests: 0,
    moves: [], // every /windows/webonly: { id, on }
    menu: { version: 1, groups: ["Test"], windows: [{ id: "TestWin", name: "Test", group: 0, open: true, webOnly: true }] },
    /** called with each snapshot before it's sent: a test can break it on purpose */
    snapshotHook: null,
    /** the bridge's dialog check: while a dialog is open the game takes acts only from it */
    blockWhileDialog: true,

    get seq() { return seq; },

    /** Adds a window (it comes full at the next poll). */
    addWindow(w) {
      const at = seq + 1;
      b.windows.push({ ...w, createdAt: at, structureAt: at, controls: w.controls.map(c => ({ ...c, changedAt: at })) });
    },
    removeWindow(ref) { b.windows = b.windows.filter(w => w.ref !== ref); },
    window(ref) { return b.windows.find(w => w.ref === ref); },
    control(ref) {
      for (const w of b.windows) { const c = w.controls.find(x => x.ref === ref); if (c) return c; }
      return null;
    },

    /** Changes a control (an object merged into it, or a function given it): it comes in the next diff. */
    change(ref, patch) {
      const c = b.control(ref);
      if (!c) throw new Error("no control " + ref);
      if (typeof patch === "function") patch(c); else Object.assign(c, patch);
      c.changedAt = seq + 1;
    },

    /** Adds a control to a window (a row appeared): the window comes full at the next poll. */
    addControl(winRef, c, index) {
      const w = b.window(winRef);
      const x = { ...c, changedAt: seq + 1 };
      if (index == null) w.controls.push(x); else w.controls.splice(index, 0, x);
      w.structureAt = seq + 1;
    },
    removeControl(ref) {
      for (const w of b.windows) {
        const i = w.controls.findIndex(x => x.ref === ref);
        if (i >= 0) { w.controls.splice(i, 1); w.structureAt = seq + 1; }
      }
    },
    /**
     * Holds the next snapshot: written when the page asks for it, sent only once the returned function is called (a poll on its way
     * while the person acts, which answers with what the game showed before the act).
     */
    holdNextSnapshot() {
      let release;
      held = new Promise(r => { release = r; });
      return () => release();
    },

    /** Sends the window whole at the next poll, its controls unchanged (a fold opened elsewhere, the language switched). */
    rebuild(winRef) { b.window(winRef).structureAt = seq + 1; },

    /** Resolves once the page has asked for a snapshot after now (so the change made before it was drawn, or failed to be). */
    async nextPoll(count = 1, timeout = 10000) {
      const n = b.polls.length + count;
      const end = Date.now() + timeout;
      while (b.polls.length < n) {
        if (Date.now() > end) throw new Error(`no poll in ${timeout} ms`);
        await new Promise(r => setTimeout(r, 20));
      }
    },
  };
  for (const w of windows) b.addWindow(w);

  function layoutOf(w) {
    if (w.layout !== undefined) return w.layout;
    return w.controls.map(c => ({ row: [{ text: c.label }, c.ref] }));
  }
  const pub = c => Object.fromEntries(Object.entries(c).filter(([k]) => !PRIVATE.has(k)));

  function snapshot(since, layout) {
    seq++;
    const snap = { version: 1, session: b.session, seq, windows: [] };
    if (b.theme != null) snap.theme = b.theme;
    for (const w of b.windows) {
      const full = since <= 0 || w.structureAt > since;
      const o = { ref: w.ref, title: w.title, module: w.module, id: w.id };
      if (w.headless) o.headless = true;
      if (w.pageOnly) o.pageOnly = true;
      if (w.dialog) o.dialog = true;
      if (b.dialogs.length && !w.dialog) o.blocked = true;
      if (full) {
        o.full = true;
        if (layout) {
          const l = layoutOf(w);
          if (l) o.layout = l;
          for (const k of ["styles", "widths", "looks", "icons", "width", "parts"]) if (w[k]) o[k] = w[k];
        }
      }
      o.controls = w.controls.filter(c => full || c.changedAt > since).map(pub);
      snap.windows.push(o);
    }
    if (b.dialogs.length) {
      const d = b.dialogs[0];
      snap.dialog = { ref: "dialog", kind: "dialog", id: d.id, label: d.label, description: d.description, items: d.items, actions: d.actions, value: d.value };
    }
    return b.snapshotHook ? b.snapshotHook(snap) ?? snap : snap;
  }

  // one step as the game takes it: an error message, or null
  function runStep(s) {
    if ((s.id && s.id.startsWith("dialog:")) || s.ref === "dialog") {
      const d = b.dialogs[0];
      if (!d) return "no dialog is open";
      if (s.id && s.id !== d.id) return `no control with id "${s.id}"`;
      if (s.action === "type") { d.value = String(s.args?.[0] ?? ""); return null; }
      if (["confirm", "cancel", "other"].includes(s.action)) { b.dialogs.shift(); return null; }
      return "a dialog does not " + s.action;
    }
    const c = b.control(s.ref);
    if (!c) return "no control " + s.ref;
    if (b.blockWhileDialog && b.dialogs.length) return "a dialog is open: answer it first";
    if (c.refuse) return c.refuse;
    if (c.disabled) return c.label + " is disabled";
    switch (s.action) {
      case "select": {
        const a = String(s.args?.[0] ?? "");
        const items = c.items || [];
        const k = /^#\d+$/.test(a) ? +a.slice(1) : items.findIndex(x => x.toLowerCase() === a.toLowerCase());
        if (!(k >= 0 && k < items.length)) return "no item " + a;
        if (c.kind === "toggles") {
          const on = new Set(c.value ? c.value.split(", ") : []);
          if (on.has(items[k])) on.delete(items[k]); else on.add(items[k]);
          b.change(c.ref, x => { x.value = items.filter(i => on.has(i)).join(", "); });
        } else b.change(c.ref, { value: items[k] });
        return null;
      }
      case "next": case "previous": {
        const list = c.cycle || [];
        const i = list.indexOf(c.value);
        b.change(c.ref, { value: list[(i + (s.action === "next" ? 1 : list.length - 1)) % list.length] });
        return null;
      }
      case "set": {
        let v = String(s.args?.[0] ?? "");
        // the game clamps: a number to its range, a text to its length
        if ((c.kind === "number" || c.kind === "stepper") && c.range) {
          const [lo, hi] = c.range.split("..").map(Number);
          const n = Math.min(hi, Math.max(lo, +v));
          if (!isFinite(n)) return "not a number: " + v;
          v = String(n);
        }
        if (c.clamp) {
          const n = +v;
          if (!isFinite(n)) return "not a number: " + v;
          v = String(Math.min(c.clamp[1], Math.max(c.clamp[0], n)));
        }
        if (c.maxLength) v = v.slice(0, c.maxLength);
        b.change(c.ref, { value: v });
        return null;
      }
      case "toggle":
        b.change(c.ref, x => { x.value = x.value === "open" ? "closed" : "open"; });
        return null;
      case "add": {
        // a registry's item goes to the end of the list
        const k = +String(s.args?.[0] ?? "").slice(1);
        if (!(c.sources || [])[k]) return "no source " + s.args?.[0];
        b.change(c.ref, x => { x.items = [...(x.items || []), x.sources[k]]; });
        return null;
      }
      case "press":
        if (c.onPress) c.onPress(b);
        return null;
    }
    return `${c.ref} does not ${s.action}`;
  }

  const body = req => new Promise(res => { let s = ""; req.on("data", d => (s += d)); req.on("end", () => res(s)); });
  // the server's own errors (AgentServer.Err): { version, error: "message" }
  const err = m => ({ version: 1, error: m });
  const json = (res, o, code = 200) => {
    res.writeHead(code, { "Content-Type": "application/json", "Cache-Control": "no-store" });
    res.end(JSON.stringify(o));
  };

  // a page file, as AgentServer.MountFor finds it: the path under the prefix ("" and "/" are the page itself)
  function fileFor(p) {
    if (b.prefix) {
      if (!p.startsWith(b.prefix)) return null;
      if (p.length !== b.prefix.length && p[b.prefix.length] !== "/") return null;
      p = p.slice(b.prefix.length);
    }
    const rest = p.replace(/^\/+/, "");
    if (rest.split("/").some(x => x === ".." || x === "." || x.includes("\\"))) return null;
    return path.join(root, rest === "" ? "index.html" : rest);
  }

  const server = http.createServer(async (req, res) => {
    try {
      const u = new URL(req.url, "http://127.0.0.1");
      const p = u.pathname;
      if (API.includes(p)) {
        if (req.headers["x-agent-token"] !== b.token) return json(res, err("missing or wrong X-Agent-Token"), 403);
        if (p === "/snapshot") {
          const since = +(u.searchParams.get("since") || 0);
          b.polls.push({ at: Date.now(), since });
          if (b.down === "network") return req.socket.destroy();
          if (b.down) return json(res, err("the game is loading a scene"), 503);
          const snap = snapshot(since, u.searchParams.get("layout") === "true");
          if (held) { const gate = held; held = null; await gate; }
          return json(res, snap);
        }
        if (p === "/act") {
          const steps = JSON.parse(await body(req)).steps;
          b.actBodies.push(steps);
          let error = null, failed = -1;
          for (const [i, s] of steps.entries()) { b.acts.push(s); error = runStep(s); if (error) { failed = i; break; } }
          // an act's error (UiAgent.Act): { step, message }
          return json(res, error ? { version: 1, error: { step: failed, message: error } } : { version: 1, acted: steps.length });
        }
        if (p === "/theme") return json(res, err("no theme in the mock"));
        if (p === "/icons") {
          b.iconRequests++;
          if (b.iconsFail > 0) { b.iconsFail--; return json(res, err("busy"), 503); }
          const from = +(u.searchParams.get("from") || 0);
          return json(res, { version: 1, icons: from === 0 ? [{ png: PNG_1PX }] : [] });
        }
        if (p === "/windows") return json(res, b.menu);
        if (p === "/windows/webonly") {
          // the window moves with its menu entry, as the game does it: its structure is unchanged, so it doesn't come full
          const id = u.searchParams.get("id"), on = u.searchParams.get("on") !== "false";
          b.moves.push({ id, on });
          for (const w of b.windows) if (w.id === id) w.pageOnly = on;
          for (const w of b.menu.windows) if (w.id === id) w.webOnly = on;
        }
        return json(res, { version: 1 });
      }
      if (b.prefix && p === b.prefix) {
        // the mount's own path (/ui): its page, under /ui/, as AgentServer redirects it
        res.writeHead(302, { Location: b.prefix + "/" + u.search, "Cache-Control": "no-store" });
        return res.end();
      }
      const file = fileFor(p);
      if (!file || !file.startsWith(root) || !fs.existsSync(file) || fs.statSync(file).isDirectory()) {
        // a path outside the page's mount goes to the bridge, which wants the token
        return json(res, err("no file " + p), b.prefix && !file ? 403 : 404);
      }
      res.writeHead(200, { "Content-Type": types[path.extname(file)] || "application/octet-stream", "Cache-Control": "no-store" });
      fs.createReadStream(file).pipe(res);
    } catch (e) {
      json(res, err(String(e)), 500);
    }
  });
  server.keepAliveTimeout = 1;
  await new Promise(r => server.listen(port, host, r));
  b.port = server.address().port;
  b.origin = `http://${host}:${b.port}`;
  b.url = b.origin + (b.prefix || "") + "/";
  b.close = () => new Promise(r => { server.closeAllConnections?.(); server.close(() => r()); });
  return b;
}
