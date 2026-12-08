#!/usr/bin/env python3
"""MCP server (stdio) for KodeKit's agent bridge (KodeKit/Agent/AgentServer.cs): an MCP client (Claude Code, another agent)
reads and drives the KodeKit windows of one mod's copy of KodeKit in a running KSP.

KSP must run with the bridge started: launched with the copy's KodeKitHost.AgentArgument and a port ("-mechjeb-ui-agent 8642"
for MechJeb), or with its KodeKitHost.AgentPortVariable set; the host then starts KodeKit.Agent.AgentServer on
127.0.0.1:<port>. This server forwards five tools to it:

  ui_snapshot(within?, readouts?)  the open windows (ref, title, module/id) and their controls (ref, kind, label, id,
                                   description, value, items, actions)
  ui_query(text?, kind?, within?)  controls whose label, value or description contains text
  ui_act(steps)                    [{ref or id, action, args?, within?}] run in order; ref is a ref ("w3.Switch#2") or a label
  ui_changes(since?)               the commits, presses, folds, dialogs and windows since an earlier call's seq, with their source
  ui_undo(source?, redo?)          undo (or redo) the latest change of a source (default agent) over every window that records undo

Register it with Claude Code, once per mod whose windows it drives (each copy of KodeKit has its own bridge and port):
  claude mcp add mechjeb-ui -- python <path>/server.py
  claude mcp add yourmod-ui -- python <path>/server.py --port 8650 --token-variable YOURMOD_UI_AGENT_TOKEN \
      --token-file <KSP>/GameData/YourMod/Plugins/PluginData/agent-token --name yourmod-ui
Options (the defaults are MechJeb's):
  --port N              the bridge's port (default: $MECHJEB_UI_AGENT_PORT, else 8642)
  --token-variable V    the environment variable that holds the token when both sides set it (the copy's
                        KodeKitHost.AgentTokenVariable; default MECHJEB_UI_AGENT_TOKEN)
  --token-file PATH     else the token file the game writes: PluginData/agent-token beside the DLL that holds the copy of
                        KodeKit (default: $MECHJEB_UI_AGENT_TOKEN_FILE, else $KSPDIR/GameData/MechJeb2/Plugins/PluginData/agent-token)
  --name NAME           the server's name for the client (default mechjeb-ui)
The game requires its token in an X-Agent-Token header. The file is read at each call: the game writes a new token at each
launch and deletes it when it quits. A game error (an "error" in the answer, "ok": false, an HTTP 403/503) is returned with
isError. Every answer of the bridge carries its protocol "version" (2). No dependencies beyond Python 3.7's standard library.
"""
import argparse
import json
import os
import sys
import urllib.parse
import urllib.error
import urllib.request


def options(argv):
    p = argparse.ArgumentParser(description="MCP server (stdio) for KodeKit's agent bridge")
    # a string default: argparse converts it only when --port isn't given, so a bad variable doesn't stop a --port
    p.add_argument("--port", type=int, default=os.environ.get("MECHJEB_UI_AGENT_PORT") or "8642")
    p.add_argument("--token-variable", default="MECHJEB_UI_AGENT_TOKEN")
    p.add_argument("--token-file", default=os.environ.get("MECHJEB_UI_AGENT_TOKEN_FILE") or os.path.join(
        os.environ.get("KSPDIR", "."), "GameData", "MechJeb2", "Plugins", "PluginData", "agent-token"))
    p.add_argument("--name", default="mechjeb-ui")
    return p.parse_args(argv)


OPT = options(sys.argv[1:])
BASE = f"http://127.0.0.1:{OPT.port}"


def token():
    t = os.environ.get(OPT.token_variable)
    if t:
        return t
    with open(OPT.token_file, encoding="utf-8") as f:
        return f.read().strip()

TOOLS = [
    {
        "name": "ui_snapshot",
        "description": "List the open windows and their controls: ref, kind (switch, checkbox, choice, tabs, list, switch3, "
                       "stepper, text, inline, combo, slider, cycle, grid, chip, items, button, disclosure, readout, meter (read-only: its value is "
                       "a sentence with the scale, the bounds and the zone), pips (read-only: \"3.5 of 5\"), table, split (resizable panels: the shares as the value, the sizes as the items), scroll (a scroll list its window named for the "
                       "agent: its offset and the most it scrolls as the value, \"25 of 300\"; other lists are not listed); the open "
                       "dialog; and the open command palette, ref \"palette\": its query as the value, its results as the items, each "
                       "with its command id in [ ] and marks (highlighted), (can't run: why), (armed: enter again runs it), its status "
                       "line as the description), label, id (the same in every language: a value control's label key, a button's text or tooltip key, a scroll list's label key, "
                       "\"#key/2\" for the second of a key in a window; none for a plain-text or icon-only button), description (what the "
                       "control does, from its tooltip), value, items, actions. Each window has its ref, title (in the game's language) and "
                       "module, also as id (the name its host gave it: in MechJeb its display module's type name, or \"CustomInfoWindow:<saved id>\"; none when the host gave none): use module and id to name "
                       "things whatever the language. Call it first, and again after an act that changes what a window shows.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "within": {"type": "string", "description": "only this window. Names a window: its module (the name its host gave it, the same in every language, e.g. MechJeb's 'MechJebModuleManeuverPlanner'; whole, case-insensitive), its ref ('w3') or a part of its shown title"},
                "readouts": {"type": "boolean", "description": "include read-only values (default true)"},
            },
        },
    },
    {
        "name": "ui_query",
        "description": "Find controls on screen whose label, value or description contains a text. Each match has its window's "
                       "title and module and, when it has one, its id.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "text": {"type": "string"},
                "kind": {"type": "string"},
                "within": {"type": "string", "description": "names a window: its module (the name its host gave it, the same in every language, e.g. MechJeb's 'MechJebModuleManeuverPlanner'; whole, case-insensitive), its ref ('w3') or a part of its shown title"},
            },
        },
    },
    {
        "name": "ui_changes",
        "description": "What happened since an earlier call: pass the seq the last answer gave (0 the first time). Each record has a "
                       "type: commit (a window's control changed; again as a gesture goes on, and when it settles), press (a button), "
                       "fold (a header), hide (a table's column), dialog (shown, then its answer), window (shown or hidden); and seq, "
                       "commit, window, module, ref, id (a commit's control, a press's button), label, kind, previous, value, source (agent: ui_act or ui_undo; pointer or keyboard: the "
                       "player; program; undo), reason (commits only: why it changed, e.g. itemPress, listNavigation, enter, step, drag, typing, "
                       "focusOut, escape, programmatic, undo, unspecified), actor, count, settled, changed. A change made by code outside the controls is not in it. "
                       "The answer's session names the game's launch: seq restarts at 0 with a new launch (reset: true when since is "
                       "past the last record); dropped: true when more than 500 records passed since your since.",
        "inputSchema": {"type": "object", "properties": {"since": {"type": "integer"}}},
    },
    {
        "name": "ui_act",
        "description": "Run steps on controls, in order, stopping at the first failure (no rollback). A step is "
                       "{ref or id, action, args?, within?}: ref is a control ref from a snapshot or a label (a label or id equal to "
                       "it, then the one label it begins, then whole words; two candidates fail with the list), id a control's id from "
                       "a snapshot (only an id matches it; ids are the same in every language), within names a window: its module (the name its host gave it, the same in every language, e.g. MechJeb's 'MechJebModuleManeuverPlanner'; whole, case-insensitive), its ref ('w3') or a part of its shown title. Refs stay with their control for its window's life: an old ref names its "
                       "control or none, never another. Actions: switch/checkbox/chip flip|set [true|false]; "
                       "choice/tabs/list/switch3/combo/grid select [item text or #n]; cycle next|previous|select [#n]; text/inline set "
                       "[text]; stepper set [text]|nudge [+n|-n] [big]; slider set [number]; colour set [#rrggbb | #rrggbbaa | r,g,b[,a] from 0 to 1]|channel [r|g|b|a|h|s|v, number from 0 to 1]; items select [row]|move [from, to]|add "
                       "[row, at]; button press; disclosure expand|collapse|toggle; table select [row]|hide [header]|sort [header, asc|desc|none]|resize [header, width|fit]; split size [panel, units]|collapse [handle]; scroll scroll [pixels, "
                       "signed, + down | top | bottom | to, offset | fraction, 0 to 1 | notches, n (+ up)] (view state, no commit; a list "
                       "that fits refuses); dialog (ref "
                       "\"dialog\") confirm|cancel|other|type [text] (its items are its buttons; a message has OK alone, and cancel closes it as Escape does); palette (ref \"palette\", while the command palette is open: in MechJeb, open it with the "
                       "MechJeb menu's Command palette button) type [query]|enter|pick [result #]|up|down|close: a command that changes "
                       "the flight (an autopilot, a node) runs only on a second enter (or pick), the first arms it and shows what it will do. "
                       "While a dialog is open only the dialog and the controls of its own window (marked dialog in the snapshot) take a step; while the palette is open the windows' controls refuse. Each value "
                       "change is one commit with the source agent; a set that didn't take is an error. Returns ok, error {step, "
                       "message}, and the acted controls' new values.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "steps": {
                    "type": "array",
                    "items": {
                        "type": "object",
                        "properties": {
                            "ref": {"type": "string"},
                            "id": {"type": "string"},
                            "action": {"type": "string"},
                            "args": {"type": "array", "items": {"type": "string"}},
                            "within": {"type": "string", "description": "names a window: its module (the name its host gave it, the same in every language, e.g. MechJeb's 'MechJebModuleManeuverPlanner'; whole, case-insensitive), its ref ('w3') or a part of its shown title"},
                        },
                        "required": ["action"],
                    },
                }
            },
            "required": ["steps"],
        },
    },
    {
        "name": "ui_undo",
        "description": "Undo (or redo) the latest change of a source over every window that records undo (in MechJeb the Maneuver Planner, the "
                       "Node Editor, and any window a test opted in): source agent (default: what ui_act changed), pointer, keyboard, "
                       "program or any. Returns ok, result (Done, Nothing, Blocked, Stale, Conflict, Busy, Failed) and how many stay undoable.",
        "inputSchema": {
            "type": "object",
            "properties": {
                "source": {"type": "string"},
                "redo": {"type": "boolean"},
            },
        },
    },
]


# no proxy: the system's http_proxy must not receive the token of a request to 127.0.0.1
OPENER = urllib.request.build_opener(urllib.request.ProxyHandler({}))


def failed(text):
    """True when the game's answer is an error: {"error": ...} or {"ok": false}."""
    try:
        a = json.loads(text)
    except ValueError:
        return True
    return isinstance(a, dict) and ("error" in a or a.get("ok") is False)


def call_game(path, query=None, body=None):
    """The game's answer and whether it is an error."""
    url = BASE + path
    if query:
        url += "?" + urllib.parse.urlencode({k: v for k, v in query.items() if v is not None})
    data = json.dumps(body).encode() if body is not None else None
    try:
        t = token()
    except OSError as e:  # the game deletes the file when it quits: no file is most often no game
        return (f"no token in {OPT.token_file} ({e.strerror}): is KSP running with the bridge on port {OPT.port}? "
                f"(else check --token-file)"), True
    req = urllib.request.Request(url, data=data, headers={"Content-Type": "application/json", "X-Agent-Token": t})
    try:
        with OPENER.open(req, timeout=20) as r:
            text = r.read().decode("utf-8")
            return text, failed(text)
    except urllib.error.HTTPError as e:  # the game's own message (403 token, 503 no host or busy) is in the body
        return e.read().decode("utf-8", "replace"), True
    except urllib.error.URLError as e:
        return f"the game does not answer on {BASE} ({e.reason}): is KSP running with the bridge on port {OPT.port}?", True


def run_tool(name, args):
    if name == "ui_snapshot":
        q = {"within": args.get("within")}
        if args.get("readouts") is False:
            q["readouts"] = "false"
        return call_game("/snapshot", q)
    if name == "ui_query":
        return call_game("/query", {k: args.get(k) for k in ("text", "kind", "within")})
    if name == "ui_changes":
        return call_game("/changes", {"since": args.get("since", 0)})
    if name == "ui_act":
        return call_game("/act", body={"steps": args.get("steps", [])})
    if name == "ui_undo":
        return call_game("/undo", body={"source": args.get("source", "agent"), "redo": bool(args.get("redo", False))})
    raise ValueError("unknown tool " + name)


def reply(id_, result=None, error=None):
    msg = {"jsonrpc": "2.0", "id": id_}
    if error is not None:
        msg["error"] = error
    else:
        msg["result"] = result
    sys.stdout.write(json.dumps(msg) + "\n")
    sys.stdout.flush()


def main():
    # JSON-RPC is UTF-8; Windows' default code page would garble a label with Δ or °
    sys.stdin.reconfigure(encoding="utf-8")
    sys.stdout.reconfigure(encoding="utf-8")
    for line in sys.stdin:
        line = line.strip()
        if not line:
            continue
        try:
            msg = json.loads(line)
        except ValueError as e:
            reply(None, error={"code": -32700, "message": f"parse error: {e}"})
            continue
        if not isinstance(msg, dict):
            reply(None, error={"code": -32600, "message": "a request is a JSON object"})
            continue
        method, id_ = msg.get("method"), msg.get("id")
        if id_ is None:
            continue  # a notification (initialized, cancelled)
        if method == "initialize":
            reply(id_, {
                "protocolVersion": msg.get("params", {}).get("protocolVersion", "2025-06-18"),
                "capabilities": {"tools": {}},
                "serverInfo": {"name": OPT.name, "version": "0.2"},
            })
        elif method == "tools/list":
            reply(id_, {"tools": TOOLS})
        elif method == "tools/call":
            p = msg.get("params", {})
            try:
                text, is_error = run_tool(p.get("name"), p.get("arguments") or {})
                reply(id_, {"content": [{"type": "text", "text": text}], "isError": is_error})
            except Exception as e:  # the game is not running, a bad step...
                reply(id_, {"content": [{"type": "text", "text": f"{type(e).__name__}: {e}"}], "isError": True})
        elif method == "ping":
            reply(id_, {})
        else:
            reply(id_, error={"code": -32601, "message": "unknown method " + str(method)})


if __name__ == "__main__":
    main()
