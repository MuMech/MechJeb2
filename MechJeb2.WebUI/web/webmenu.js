// The page's own menu: the header's "Windows" button opens and closes it, in the page only (the game's menu stays as it is). It lists
// the menu's windows from GET /windows, grouped as in the game, and a tick opens or closes one (POST /windows/open). A window
// opened from here is shown only in the page, never on the game's screen; one already open in the game stays there until its
// "Show here" button moves it to the page (POST /windows/webonly), as the game's menu has "Show in game" for the page's windows.
// Needs MechJeb's /windows route: on a game without it the button is hidden.

const el = (tag, attrs = {}, ...kids) => {
  const e = document.createElement(tag);
  for (const [k, v] of Object.entries(attrs)) e.setAttribute(k, v);
  e.append(...kids);
  return e;
};

// open on the game's screen, and one this page can show
const inGame = w => w.open && !w.webOnly && !w.gameOnly;

export function setupMenu(button, panel, token) {
  // gen counts the clicks: a list asked for before the last click is old, and isn't drawn over the tick just made
  let open = false, busy = false, list = null, gen = 0;

  async function load() {
    try {
      const r = await fetch("/windows", { headers: { "X-Agent-Token": token() }, cache: "no-store" });
      if (!r.ok) return null;
      // a game without the route answers an error ("unknown path"): no menu then
      const j = await r.json();
      const has = Array.isArray(j.windows) && Array.isArray(j.groups);
      button.hidden = !has;
      return has ? j : null;
    } catch { return null; }
  }

  // a window opened or closed, or moved to the page or the game's screen
  async function post(path) {
    gen++;
    busy = true;
    try {
      await fetch(path, { method: "POST", headers: { "X-Agent-Token": token() } });
    } catch { /* the next refresh shows the game's state */ }
    busy = false;
    refresh();
  }
  const setOpen = (id, on) => post("/windows/open?id=" + encodeURIComponent(id) + "&open=" + on);
  const setHere = (id, on) => post("/windows/webonly?id=" + encodeURIComponent(id) + "&on=" + on);

  function draw(data) {
    // the same rows are kept while the list is the same windows, so a tick being pressed isn't replaced under the pointer
    const shape = JSON.stringify(data.windows.map(w => [w.id, w.name, w.group]));
    if (list && list.shape === shape) {
      for (const w of data.windows) {
        const { box, here } = list.rows.get(w.id);
        if (box.checked !== w.open) box.checked = w.open;
        here.hidden = !inGame(w);
      }
      return;
    }
    list = { shape, rows: new Map() };
    const cols = el("div", { class: "menu-cols" });
    data.groups.forEach((name, g) => {
      const ws = data.windows.filter(w => w.group === g);
      if (!ws.length) return;
      const col = el("div", { class: "menu-group" }, el("div", { class: "hdr" }, name));
      for (const w of ws) {
        const box = el("input", { type: "checkbox" });
        box.checked = w.open;
        // a window shown on the game's screen only: listed, its tick the game's state, not to be changed from here
        if (w.gameOnly) box.disabled = true;
        box.addEventListener("change", () => setOpen(w.id, box.checked));
        const row = el("label", { class: "menu-row" + (w.gameOnly ? " gameonly" : ""),
          title: w.gameOnly ? "Shown on the game's screen only" : "Open it in this page, or close it" }, box, el("span", {}, w.name));
        const here = el("button", { class: "hbtn", type: "button", title: "Move this window from the game's screen to this page" }, "Show here");
        here.hidden = !inGame(w);
        here.addEventListener("click", () => setHere(w.id, true));
        list.rows.set(w.id, { box, here });
        col.append(el("div", { class: "menu-line" }, row, here));
      }
      cols.append(col);
    });
    panel.replaceChildren(cols);
  }

  async function refresh() {
    const asked = gen;
    const data = await load();
    if (data && open && !busy && asked === gen) draw(data);
  }

  button.addEventListener("click", () => {
    open = !open;
    panel.hidden = !open;
    button.classList.toggle("on", open);
    if (open) refresh();
  });

  // a headless window's own ✕ and "show in game" (app.js): the window closes, or comes back to the game's screen
  const close = id => setOpen(id, false);
  const showInGame = id => setHere(id, false);

  // follows the game while it's open (a window closed by its ✕, or in the game)
  return { poll: () => { if (open) refresh(); }, probe: () => load(), close, showInGame };
}
