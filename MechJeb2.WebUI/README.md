# MechJeb2.WebUI

MechJeb's windows in a web browser, on the agent bridge (`MechJeb2.UI/KodeKit/Agent`). An optional DLL: MechJeb runs the same without it.

- **What it does:** when the game starts, it serves the page in `web/` (compiled in as resources named `web/<path>`) at `/ui` on the bridge, with `AgentServer.ServeFiles`. The page reads the windows through the bridge's diff snapshot (`GET /snapshot?since=n`) twice a second, draws each control with a ui-sdk web component, and sends what a person changes as the bridge's acts (`POST /act`): a press, a set, a select, a fold's toggle, and the game's dialogs (confirm, other, cancel, a prompt's text). The game decides, as for any agent: a refused act shows in the page's status line.
- **The layout:** the page asks for each window's layout (`layout=true`, sent with a window when it comes whole: opened, a fold opened or closed, the language switched) and draws the window from it as the game lays it out: the title bar's icons in the card's header, section headers, rules, labels beside their controls, rows, button grids, property grids as shared columns, and each fold's content under it. A control the layout doesn't place goes at the end; with a bridge that sends no layout, the page lists one control per row with its label.
- **Off by default:** the bridge listens only when KSP is launched with `-mechjeb-ui-agent <port>` (or `MECHJEB_UI_AGENT_PORT` set). Then open `http://127.0.0.1:<port>/ui/#token=<token>`, the token being the bridge's (`GameData/MechJeb2/Plugins/PluginData/agent-token`), or open `/ui/` and paste it.
- **The token:** the page takes it from the URL's fragment (a browser never sends one), keeps it for the tab only (`sessionStorage`), takes it off the address bar, and sends it in `X-Agent-Token` as any client does. The bridge lets a request from the page's own origin through to that check; every other web origin is refused. The page's files hold nothing secret: they are served with no token.
- **The page:** plain HTML, CSS and JavaScript (an ES module), no build step and nothing loaded from elsewhere. Its Content-Security-Policy allows only its own files, the bridge and `data:` images (ui-sdk's icons); `<meta property="csp-nonce">` with no nonce makes ui-sdk adopt constructed style sheets, which the policy allows.

| The bridge's kind | ui-sdk component | What a person does → act |
|---|---|---|
| button | `ui-button` | press |
| switch; checkbox, chip | `ui-switch`; `ui-checkbox` | set true/false |
| choice, tabs, cycle, switch3, toggles | `ui-segmented-control` | select |
| combo, list | `ui-select` | select |
| number, stepper (a numeric value) | `ui-number-input`, min/max from the range | set, when committed |
| text, time, inline, slider, range, and a number whose value isn't one | `ui-input` | set, on Enter or leaving it changed |
| disclosure | `ui-toggle` | toggle |
| readout and any other kind | its value as text | – |
| the dialog | `ui-alert-dialog` | type, confirm, other, cancel (Escape) |

## ui-sdk

`web/uisdk/` holds files of ui-sdk's web components (Vercel's `vercel-labs/ui`, the `@ui-sdk/web` npm package; Apache-2.0, `uisdk-LICENSE.md`, shipped as `LICENSE-ui-sdk.md`), copied as the package ships them: the version is in `web/uisdk/VERSION`. Only the components the page imports and the modules they import are copied, with `web.css`. To change the version or add a component (to `COMPONENTS` in the script and an `import` in `app.js`):

```
npm pack @ui-sdk/web@<version>          # in an empty folder, then unpack the .tgz
python -I vendor-uisdk.py <its package folder> <version>
```

The page's design follows MechJeb's: KodeKit's headless models took their behaviours from ui-sdk, and the bridge's kinds are ui-sdk's.
