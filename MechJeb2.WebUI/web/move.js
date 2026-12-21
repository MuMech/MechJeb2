// The windows' places in the page: each window is placed where it was last dragged (kept per window id in this browser's
// localStorage), or, the first time it shows, in the first free spot from the top left, as the game's own windows have places of
// their own. A window is dragged by its title row (not by its buttons), comes above the others when pressed, and stays inside
// the page's left and top edges. These are the page's places only: the game's windows keep theirs.

const KEY = "mechjeb-window-places";
const GAP = 12;
let places = {};
try { places = JSON.parse(localStorage.getItem(KEY) || "{}") || {}; } catch { places = {}; }
// places kept by a window's ref (w12) by older pages: a ref is the launch's own, so they only piled up
for (const k of Object.keys(places)) if (/^w\d+$/.test(k)) delete places[k];
let top = 1;

// a window with no id or title is placed, under a key of its own for this visit, but not remembered
let unnamed = 0;
const remembered = id => !id.startsWith("\u0001");
const save = () => {
  const kept = {};
  for (const [k, v] of Object.entries(places)) if (remembered(k)) kept[k] = v;
  try { localStorage.setItem(KEY, JSON.stringify(kept)); } catch { /* private mode: places last the visit */ }
};

function moveTo(box, x, y) {
  box.style.left = Math.max(0, Math.round(x)) + "px";
  box.style.top = Math.max(0, Math.round(y)) + "px";
}

const rectOf = b => ({ x: b.offsetLeft, y: b.offsetTop, w: b.offsetWidth, h: b.offsetHeight });
const meets = (a, b) => a.x < b.x + b.w + GAP && b.x < a.x + a.w + GAP && a.y < b.y + b.h + GAP && b.y < a.y + a.h + GAP;

// the first free spot for a box among the others: the page's corner, right of each window or under it, read top to bottom
function freeSpot(main, box) {
  // the windows placed already (a new one not yet placed has no data-place)
  const others = [...main.children].filter(b => b !== box && b.dataset.place && !b.hidden).map(rectOf);
  const w = box.offsetWidth, h = box.offsetHeight, room = Math.max(main.clientWidth - GAP, w + GAP);
  const spots = [{ x: GAP, y: GAP }];
  for (const o of others) spots.push({ x: o.x + o.w + GAP, y: o.y }, { x: o.x, y: o.y + o.h + GAP }, { x: GAP, y: o.y + o.h + GAP });
  spots.sort((a, b) => a.y - b.y || a.x - b.x);
  for (const s of spots) {
    const r = { x: s.x, y: s.y, w, h };
    if (s.x + w <= room && !others.some(o => meets(r, o))) return s;
  }
  return { x: GAP, y: others.reduce((m, o) => Math.max(m, o.y + o.h + GAP), GAP) };
}

/**
 * Windows new in the page, already in it ([box, id] pairs): those with a kept place first, then each other one in the first free
 * spot, which is kept too, so a reload finds every window where it was. Each is draggable by its title row.
 */
export function placeWindows(main, fresh) {
  fresh = fresh.map(([box, id]) => [box, id || "\u0001" + ++unnamed]);
  const kept = fresh.filter(([, id]) => places[id]), rest = fresh.filter(([, id]) => !places[id]);
  for (const [box, id] of kept) { moveTo(box, places[id][0], places[id][1]); box.dataset.place = id; }
  for (const [box, id] of rest) {
    const s = freeSpot(main, box);
    moveTo(box, s.x, s.y);
    box.dataset.place = id;
    places[id] = [box.offsetLeft, box.offsetTop];
  }
  if (rest.length) save();
  for (const [box] of fresh) { box.style.zIndex = String(top++); draggable(main, box); }
  fitMain(main);
}

/**
 * A window drawn again (it came whole from the bridge), its new box in the page already: the new box takes the old one's place and
 * order, and its drag if one goes on, with the pointer captured on its new head (the old head's capture left the page with it).
 */
export function keepPlace(main, from, to) {
  to.dataset.place = from.dataset.place;
  to.style.left = from.style.left;
  to.style.top = from.style.top;
  to.style.zIndex = from.style.zIndex;
  draggable(main, to);
  if (drag && drag.box === from) {
    drag.box = to;
    const head = to.querySelector(".head");
    head?.classList.add("dragging");
    // the pointer already up (its release not seen yet): the next move ends the drag
    try { head?.setPointerCapture(drag.id); } catch { /* not down any more */ }
  }
}

// the drag going on: its box (a window drawn again mid-drag hands it to its new box, keepPlace) and the pointer's offset in it. The
// pointer is followed on the page's window, so a head that leaves the page doesn't end the drag; a move with no button down (the
// button let go outside the page while the pointer was not captured) ends it
let drag = null;

function draggable(main, box) {
  const head = box.querySelector(".head");
  if (!head) return;
  head.addEventListener("pointerdown", e => {
    box.style.zIndex = String(top++);
    if (e.button !== 0 || drag || e.target.closest("button, ui-button, input, ui-toggle")) return;
    e.preventDefault();
    // captured too, so the drag goes on past the page's edge and its release is seen there; a window drawn again captures it on its
    // new head (keepPlace)
    head.setPointerCapture(e.pointerId);
    drag = { box, id: e.pointerId, x0: e.clientX - box.offsetLeft, y0: e.clientY - box.offsetTop };
    head.classList.add("dragging");
    const move = m => {
      if (!drag || m.pointerId !== drag.id) return;
      if (m.buttons === 0) end(m);
      else moveTo(drag.box, m.clientX - drag.x0, m.clientY - drag.y0);
    };
    const end = m => {
      if (!drag || m.pointerId !== drag.id) return;
      const b = drag.box;
      drag = null;
      b.querySelector(".head")?.classList.remove("dragging");
      window.removeEventListener("pointermove", move);
      window.removeEventListener("pointerup", end);
      window.removeEventListener("pointercancel", end);
      places[b.dataset.place] = [b.offsetLeft, b.offsetTop];
      save();
      fitMain(main);
    };
    window.addEventListener("pointermove", move);
    window.addEventListener("pointerup", end);
    window.addEventListener("pointercancel", end);
  });
}

/** The page's height (and width) follows its windows, which are placed absolutely, so it scrolls to reach all of them. */
export function fitMain(main) {
  let h = 0, w = 0;
  for (const b of main.children) if (b.classList.contains("win") && !b.hidden) {
    h = Math.max(h, b.offsetTop + b.offsetHeight);
    w = Math.max(w, b.offsetLeft + b.offsetWidth);
  }
  main.style.minHeight = h + GAP + "px";
  main.style.minWidth = w + GAP + "px";
}

/** Forgets every kept place and lays the windows out again, from the top left. */
export function arrange(main) {
  places = {};
  const boxes = [...main.children].filter(b => b.dataset.place);
  const ids = boxes.map(b => b.dataset.place);
  for (const b of boxes) delete b.dataset.place;
  boxes.forEach((b, i) => {
    const s = freeSpot(main, b);
    moveTo(b, s.x, s.y);
    b.dataset.place = ids[i];
    places[ids[i]] = [b.offsetLeft, b.offsetTop];
  });
  save();
  fitMain(main);
}
