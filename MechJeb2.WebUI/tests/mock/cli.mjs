// The mock bridge by hand: node mock/cli.mjs <path to web/> [port: 8799] [host: 127.0.0.1; 0.0.0.0 for a browser in a container]
// Then open http://127.0.0.1:8799/ui/#token=test. It shows the test window (bridge.mjs, testWindow); the routes under /mock/
// change it while the page polls: POST /mock/full (a read-out row appears: the window comes full), /mock/items (a combo's items
// change in a diff), /mock/dialog (two dialogs queued), /mock/down?on=true|false (503s); GET /mock/acts, /mock/polls.
import http from "node:http";
import { createBridge, ctl } from "./bridge.mjs";

const root = process.argv[2] || "../web";
const port = +(process.argv[3] || 8799);
const host = process.argv[4] || "127.0.0.1";
const b = await createBridge({ root, prefix: "/ui", port: port + 1, host: "127.0.0.1" });

// the control routes, on the same port as the page: proxied to the bridge for everything else
const json = (res, o) => { res.writeHead(200, { "Content-Type": "application/json" }); res.end(JSON.stringify(o)); };
let extra = 0;
http.createServer((req, res) => {
  const u = new URL(req.url, "http://127.0.0.1");
  switch (u.pathname) {
    case "/mock/acts": return json(res, b.acts);
    case "/mock/polls": return json(res, b.polls);
    case "/mock/full": b.addControl("w1", ctl("w1.x" + ++extra, "readout", "Altitude", "1000 m")); return json(res, { ok: true });
    case "/mock/items": b.change("w1.c5", { items: ["KSC", "Island", "Desert"] }); return json(res, { ok: true });
    case "/mock/dialog":
      b.dialogs = [
        { id: "dialog:1", label: "Delete window?", description: "First", items: ["Delete", "Cancel"], actions: ["confirm", "cancel"] },
        { id: "dialog:2", label: "Remove nodes?", description: "Second", items: ["Remove", "Cancel"], actions: ["confirm", "cancel"] },
      ];
      return json(res, { ok: true });
    case "/mock/down": b.down = u.searchParams.get("on") !== "false"; return json(res, { down: b.down });
  }
  const p = http.request({ host: "127.0.0.1", port: b.port, path: req.url, method: req.method, headers: req.headers }, r => {
    res.writeHead(r.statusCode, r.headers);
    r.pipe(res);
  });
  req.pipe(p);
}).listen(port, host, () => console.log(`mock bridge on http://127.0.0.1:${port}/ui/#token=test serving ${root}`));
