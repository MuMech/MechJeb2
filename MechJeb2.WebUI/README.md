# MechJeb2.WebUI

MechJeb's windows in a web browser, on the agent bridge (`MechJeb2.UI/KodeKit/Agent`). An optional DLL: MechJeb runs the same without it.

- **What it does:** when the game starts, it serves the page in `web/` (compiled in as resources named `web/<path>`) at `/ui` on the bridge, with `AgentServer.ServeFiles`. The page reads the windows through the bridge's diff snapshot (`GET /snapshot?since=n`) twice a second, draws each control with a ui-sdk web component, and sends what a person changes as the bridge's acts (`POST /act`): a press, a set, a select, a fold's toggle, and the game's dialogs (confirm, other, cancel, a prompt's text). The game decides, as for any agent: a refused act shows in the page's status line.
- **The layout:** the page asks for each window's layout (`layout=true`, sent with a window when it comes whole: opened, a fold opened or closed, the language switched) and draws the window from it as the game lays it out: the title bar's icons in the card's header, section headers, rules, labels beside their controls, rows, button grids, property grids as shared columns, and each fold's content under it. A control the layout doesn't place goes at the end; with a bridge that sends no layout, the page lists one control per row with its label.
- **The look:** the game's own. The page fetches the theme (`GET /theme`: colours, font, sizes, and the skin's sprites as PNG images with their 9-slice borders) and, again, whenever a snapshot's `theme` version changes (a skin or a scale change). `theme.js` turns it into one style sheet: each element (window, button, toggle, field, box) and each rule of the skin's style sheet becomes a CSS rule, the sprite as a `border-image`, the rule's states (`StyleFlags`) as ui-sdk's state attributes (`data-checked`, `data-pressed`, `:hover`, `:disabled`…) on the part the rule names (`switch`, `segmented`, `button.primary`, `title-icon.close`…). Each control carries its part as `data-mj` (from the layout's `styles`) and the game's width (`widths`); each window the game's width. ui-sdk's components draw nothing themselves, and its `web.css` is not used: `style.css` holds the structure, in a cascade layer so the theme's rules come first.
- **Moving the windows:** each window is dragged by its title row (not its buttons) and comes above the others when pressed. Its place is kept per window (the bridge's window id, its module) in the browser's `localStorage`, so a reload or a window opened again finds it there; a window new to the page goes to the first free spot from the top left, which is kept too. A window drawn again (a fold opened, the language switched) keeps its place. The header's Arrange button forgets the places and lays the windows out again. These are the page's places only: the game's windows keep their own (`move.js`).
- **The page's own menu:** the header's Windows button opens a menu drawn from MechJeb's `GET /windows` (the game's menu's windows, grouped as there; "(game)" marks one open on the game's screen). A tick opens or closes a window through `POST /windows/open`; one opened there is shown only in the page. It needs no game menu open, and is hidden on a game without the route (`webmenu.js`).
- **Icons:** an icon button (Close, Undo and Redo, a custom window's Edit and Copy) shows the game's icon, from the layout's `icons` and `GET /icons` (each sprite fetched once), drawn as a mask in the text colour the theme gives its style part, as the game tints it; its label is its tooltip.
- **Off by default:** the bridge listens only when KSP is launched with `-mechjeb-ui-agent <port>` (or `MECHJEB_UI_AGENT_PORT` set). Then open `http://127.0.0.1:<port>/ui/#token=<token>`, the token being the bridge's (`GameData/MechJeb2/Plugins/PluginData/agent-token`), or open `/ui/` and paste it.
- **The token:** the page takes it from the URL's fragment (a browser never sends one), keeps it for the tab only (`sessionStorage`), takes it off the address bar, and sends it in `X-Agent-Token` as any client does. The bridge lets a request from the page's own origin through to that check; every other web origin is refused. The page's files hold nothing secret: they are served with no token.
- **The page:** plain HTML, CSS and JavaScript (an ES module), no build step and nothing loaded from elsewhere. Its Content-Security-Policy allows only its own files, the bridge and `data:` images (ui-sdk's icons); `<meta property="csp-nonce">` with no nonce makes ui-sdk adopt constructed style sheets, which the policy allows.

| The bridge's kind | ui-sdk component | What a person does → act |
|---|---|---|
| button | `ui-button` | press |
| switch; checkbox | `ui-switch`; `ui-checkbox` | set true/false |
| chip | `ui-toggle` | set true/false |
| choice, tabs, cycle, switch3, toggles | `ui-segmented-control` | select |
| combo, list | `ui-select` | select |
| number, stepper (a numeric value) | `ui-number-input`, min/max from the range | set, when committed |
| text, time, inline, slider, range, and a number whose value isn't one | `ui-input` | set, on Enter or leaving it changed, or at once when set through its `api` (an agent's `setValue`) |
| disclosure | `ui-toggle` | toggle |
| readout and any other kind | its value as text | – |
| the dialog | `ui-alert-dialog` | type, confirm, other, cancel (Escape) |

## ui-sdk

`web/uisdk/` holds files of ui-sdk's web components (Vercel's `vercel-labs/ui`, the `@ui-sdk/web` npm package; Apache-2.0, `uisdk-LICENSE.md`, shipped as `LICENSE-ui-sdk.md`), copied as the package ships them: the version is in `web/uisdk/VERSION`. Only the components the page imports and the modules they import are copied. To change the version or add a component (to `COMPONENTS` in the script and an `import` in `app.js`):

```
npm pack @ui-sdk/web@<version>          # in an empty folder, then unpack the .tgz
python -I vendor-uisdk.py <its package folder> <version>
```

The page's design follows MechJeb's: KodeKit's headless models took their behaviours from ui-sdk, and the bridge's kinds are ui-sdk's.
