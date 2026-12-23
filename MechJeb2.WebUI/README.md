# MechJeb2.WebUI

MechJeb's windows in a web browser, on the agent bridge (`MechJeb2.UI/KodeKit/Agent`). An optional DLL: MechJeb runs the same without it.

- **What it does:** when the game starts, it serves the page in `web/` (compiled in as resources named `web/<path>`) at `/ui` on the bridge, with `AgentServer.ServeFiles`. The page reads the windows through the bridge's diff snapshot (`GET /snapshot?layout=true&since=n`), draws each control with a ui-sdk web component, and sends what a person changes as the bridge's acts (`POST /act`): a press, a set, a select, a fold's toggle, an arrow selector's previous and next, and the game's dialogs (confirm, other, cancel, a prompt's text). The game decides, as for any agent: a refused act's message shows beside the status line until the next accepted act, or for a few seconds.
- **Polling:** twice a second while the tab is seen; every 5 s while it is hidden, which still tells the game a client is there (a question asked in the page only is dismissed after 120 s with no request from any client; a browser may slow a hidden tab's timer to once a minute); after a failed poll, longer waits, up to 5 s. "no game" is a game that doesn't answer; "page error" is a fault in the page's own drawing, logged once in the browser's console.
- **A window is in one place at a time,** the game or the page. The page draws only the windows the snapshot marks `pageOnly`, never the ones on the game's screen (nor the game's menu). A window opened from the page (its menu, or a button in another window it shows) opens there. The button in a window's title bar shows where it is, `1` for KSP's screen, `2` for SideView's, `W` for the page, and a press moves it to the next one there is. When the server stops, the page's windows come back to the game and stay there until they are sent to the page again; with a server left on, they are in the page again in the next flight or editor session.
- **How a window is in the page:** it is built as a hidden uGUI window, which the page draws from the bridge. With `KodeHost.HeadlessPages` on, one whose view builds headless has no uGUI object in the game at all (the snapshot marks it `headless`): the page draws it from the same layout and puts two buttons in its title row, W (`POST /windows/webonly?id=<id>&on=false`: back to the game's screen, still open) and ✕ (`POST /windows/open?id=<id>&open=false`). A question a page-only window asks (a confirmation) is answered in the page; the game shows a notice that one waits there.
- **A window drawn again** (it came whole: a row appeared, a fold opened, the language switched) keeps what the person was doing: the focused control (by its ref), the text typed in it and its selection, and an open list. A control whose items or kind changed in a diff is drawn again the same way. A field shows the game's value once it is committed (the game may clamp it), even while it keeps the focus.
- **The layout:** the page asks for each window's layout (`layout=true`, sent with a window when it comes whole: opened, a fold opened or closed, the language switched) and draws the window from it as the game lays it out: the title bar's icons in the card's header, section headers, rules, labels beside their controls, rows, button grids, property grids as shared columns, and each fold's content under it. A row is one line, as in the game: its texts and buttons are never cut below their own text, its fields, drop-downs and sliders give the room (a row the game wraps, wraps). A text stands on its side, in its tone, on the game's line breaks. The bridge gives no sizes: a window is as wide as what it holds, and doesn't shrink while its values change; the cells of a hand-made column keep the width their view gave them. Pictures (a graph, a map, a navball's markers) are the game's only: the page draws the controls around them. A control the layout doesn't place goes at the end; with a bridge that sends no layout, the page lists one control per row with its label.
- **The look:** the game's own. The page fetches the theme (`GET /theme`: colours, font, sizes, and the skin's sprites as PNG images with their 9-slice borders) and, again, whenever a snapshot's `theme` stamp changes (a skin, scale or opacity change; an opacity slider being dragged changes it once, half a second after it stops). `theme.js` turns it into one style sheet: each element (window, button, toggle, field, box) and each rule of the skin's style sheet becomes a CSS rule, the sprite as a `border-image`, the rule's states (`StyleFlags`) as ui-sdk's state attributes (`data-checked`, `data-pressed`, `:hover`, `:disabled`…) on the part the rule names (`switch`, `segmented`, `button.primary`, `title-icon.close`…). Each control carries its part as `data-mj` (from the layout's `styles`) and the game's width (`widths`); each window the game's width. ui-sdk's components draw nothing themselves, and its `web.css` is not used: `style.css` holds the structure, in a cascade layer so the theme's rules come first.
- **Moving the windows:** each window is dragged by its title row (not its buttons) and comes above the others when pressed. Its place is kept per window (the bridge's window id, its module, else its title; a window with neither is placed but not remembered) in the browser's `localStorage`, so a reload or a window opened again finds it there; a window new to the page goes to the first free spot from the top left, which is kept too. A window drawn again (a fold opened, the language switched) keeps its place. The header's Arrange button forgets the places and lays the windows out again. These are the page's places only: the game's windows keep their own (`move.js`).
- **The page's own menu:** the header's Windows button opens a menu drawn from MechJeb's `GET /windows` (the game's menu's windows, grouped as there). A tick opens or closes a window through `POST /windows/open`; one opened there is shown only in the page. One open on the game's screen has a "Show here" button, which moves it to the page (`POST /windows/webonly`), as the game's menu has "Show in game" for the page's windows. It needs no game menu open, and is hidden on a game without the route (`webmenu.js`).
- **Icons:** an icon button (Close, Undo and Redo, a custom window's Edit and Copy) shows the game's icon, from the layout's `icons` and `GET /icons` (each sprite fetched once), drawn as a mask in the text colour the theme gives its style part, as the game tints it; its label is its tooltip.
- **Off by default:** turn it on in the Web UI window (MechJeb's menu, in flight or the editor; the window is there only with this DLL), then press Open in browser. The switch, the port (8765) and the network access are saved with MechJeb's global settings: left on, the server starts again with each flight and editor session (`WebServer.cs`, `WebUiAutoStart.cs`).
- **Other devices:** the server listens on 127.0.0.1 only, unless "Allow other devices on the network" is on: then on every IPv4 address of the machine, and Copy address gives the address of the network card the default route uses (with a VPN, that may be the VPN's). Plain HTTP: whoever has the address, or can read the network's traffic, controls MechJeb. Turning the server off and on makes a new token, which cuts off every device that had the old one. The system's firewall may have to let KSP in.
- **From the launch:** KSP launched with `-mechjeb-ui-agent <port>` (or `MECHJEB_UI_AGENT_PORT` set) also starts it, on 127.0.0.1 only, without changing the saved settings. The page is at `http://127.0.0.1:<port>/ui/#token=<token>`, the token being the bridge's (`GameData/MechJeb2/Plugins/PluginData/agent-token`), or open `/ui/` and paste it.
- **The token:** the page takes it from the URL's fragment (a browser never sends one), keeps it for the tab only (`sessionStorage`), takes it off the address bar, and sends it in `X-Agent-Token` as any client does. The bridge lets a request from the page's own origin through to that check; every other web origin is refused. The page's files hold nothing secret: they are served with no token.
- **The page:** plain HTML, CSS and JavaScript (an ES module), no build step and nothing loaded from elsewhere. Its Content-Security-Policy allows only its own files, the bridge and `data:` images (ui-sdk's icons); `<meta property="csp-nonce">` with no nonce makes ui-sdk adopt constructed style sheets, which the policy allows.

| The bridge's kind | ui-sdk component | What a person does → act |
|---|---|---|
| button | `ui-button` | press |
| switch; checkbox | `ui-switch`; `ui-checkbox` | set true/false |
| chip | `ui-toggle` | set true/false |
| choice, tabs, switch3, grid (when it lists items), cycle with items | `ui-segmented-control` | select `#n` (the item's index, so two items of one name stay apart) |
| cycle with no items (an arrow selector) | two `ui-button`s around its value | previous, next |
| toggles (a multi-select) | a `ui-toggle` per item | select `#n` (turns that item over) |
| combo, list | `ui-select` | select `#n` |
| number, stepper (a numeric value) | `ui-number-input`, min/max from the range | set, when committed |
| slider (with a range) | a range input, in decades when the game's is logarithmic | set, a few times a second while dragged, and when let go |
| items (a list) | a button per row, and one per add source where the layout places them | select `#n`; add `#n` |
| table | a `table`: its columns on the game's sides, the highlighted or selected row marked | – |
| meter | its label, a bar and its value | – |
| text, time, inline, key (a shortcut's key names, `RightControl+Y`), range, and a number or a slider whose value isn't one | `ui-input` | set, on Enter or leaving it changed, or at once when set through its `api` (an agent's `setValue`) |
| disclosure | `ui-toggle` | toggle |
| readout and any other kind | its value as text | – |
| the dialog | `ui-alert-dialog` | type, confirm, other, cancel (Escape), each step naming the dialog by its `id` (the game refuses a step for a dialog no longer shown, so a double click can't answer the next one); its buttons are off from a click until the next snapshot |

## Tests

`tests/` holds the page's browser tests: Playwright drives Chromium on the page in `web/`, served by a mock of the agent bridge (`tests/mock/bridge.mjs`, the bridge's JSON shapes, no KSP) that each test starts with its own windows and changes while the page polls (a value, new items, a row that makes the window come whole, a dialog queue, the game down). They check what a person does and sees: the acts sent, refusals shown, a rebuild keeping the focus and typed text, the polls' pace, the token checks.

```
cd MechJeb2.WebUI/tests
npm ci
npx playwright install chromium
npm test
```

- A test named after a review finding (G7…, M1, L2…) checks that finding. One not fixed yet calls `todo("<id>")`: reported as skipped, and run with `WEBUI_RUN_TODO=1 npm test` to see whether a fix makes it pass; take the call out once it does.
- `WEBUI_WEB=<folder> npm test` tests another copy of `web/` (an older version, to see which tests catch its bugs).
- `npm run mock` serves the page with the mock at `http://127.0.0.1:8799/ui/#token=test`, to look at it in a browser (`tests/mock/cli.mjs` lists its `/mock/` routes).
- CI runs them in their own job (`webui-tests` in `.github/workflows/build.yml`), apart from the .NET build.

## ui-sdk

`web/uisdk/` holds files of ui-sdk's web components (Vercel's `vercel-labs/ui`, the `@ui-sdk/web` npm package; Apache-2.0, `uisdk-LICENSE.md`, shipped as `LICENSE-ui-sdk.md`), copied as the package ships them: the version is in `web/uisdk/VERSION`. Only the components the page imports and the modules they import are copied. To change the version or add a component (to `COMPONENTS` in the script and an `import` in `app.js`):

```
npm pack @ui-sdk/web@<version>          # in an empty folder, then unpack the .tgz
python -I vendor-uisdk.py <its package folder> <version>
```

The page's design follows MechJeb's: KodeKit's headless models took their behaviours from ui-sdk, and the bridge's kinds are ui-sdk's.
