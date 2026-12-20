# MechJeb2.WebUI

MechJeb's windows in a web browser, on the agent bridge (`MechJeb2.UI/KodeKit/Agent`). An optional DLL: MechJeb runs the same without it.

- **What it does:** when the game starts, it serves the page in `web/` (compiled in as resources named `web/<file>`) at `/ui` on the bridge, with `AgentServer.ServeFiles`. The page reads the windows through the bridge's diff snapshot (`GET /snapshot?since=n`), twice a second, and shows them read-only.
- **Off by default:** the bridge listens only when KSP is launched with `-mechjeb-ui-agent <port>` (or `MECHJEB_UI_AGENT_PORT` set). Then open `http://127.0.0.1:<port>/ui/#token=<token>`, the token being the bridge's (`GameData/MechJeb2/Plugins/PluginData/agent-token`), or open `/ui/` and paste it.
- **The token:** the page takes it from the URL's fragment (a browser never sends one), keeps it for the tab only (`sessionStorage`), takes it off the address bar, and sends it in `X-Agent-Token` as any client does. The bridge lets a request from the page's own origin through to that check; every other web origin is refused. The page's files hold nothing secret: they are served with no token.
- **The page:** plain HTML, CSS and JavaScript, no build step and nothing loaded from elsewhere (its Content-Security-Policy allows only its own files and the bridge).
