// The game's skin as a style sheet: the bridge's /theme (KodeKit's theme: sizes, colours, element sprites by state, and the skin's
// style rules) turned into CSS on ui-sdk's parts, adopted as a constructed sheet (the page's CSP allows no inline style).
// Each control's root carries data-mj, its style part in the game (the snapshot's "styles"); a part inside a widget (a switch's
// knob, a segment) is found by its ui-sdk slot. Every selector is wrapped in :where(), so a later rule wins over an earlier one of
// any shape, and the rules are written in KodeKit's order of precedence: fewer state flags first, then the sheet's own order.

const FLAG = { hover: 1, press: 2, focus: 4, on: 8, disabled: 16, invalid: 32, highlighted: 64, busy: 128 };

// a part of the game's sheet: where it is on the page, and how each state shows there
const segments = part => ({ sel: `ui-segmented-control[data-mj="${part}"] > ui-segmented-control-item`, on: "[data-checked]" });
const PARTS = {
  "switch": { sel: "ui-switch", on: "[data-checked]" },
  // the knob is the widget's own round sprite, coloured by the rule
  "switch-knob": { sel: "ui-switch-thumb", on: "[data-checked]", within: "ui-switch", color: true },
  // a choice's segments, a row of pills, tabs: the part is the control's (data-mj), its look on each segment
  "segmented": segments("segmented"),
  "segmented-pill": segments("segmented-pill"),
  // (segmented-tab-attention, a tab the game marks in another colour, is one tab's, not the control's: it looks as the others)
  "segmented-tab": { ...segments("segmented-tab"), sel: `ui-segmented-control[data-mj^="segmented-tab"] > ui-segmented-control-item` },
  "stepper-field": { sel: "ui-number-input.stepper > ui-number-input-group", focus: ":focus-within" },
  "stepper-button": { sel: "ui-number-input-decrement > button, ui-number-input-increment > button", disabled: ":disabled" },
  "chip": { sel: "ui-toggle[data-mj=chip] > button", on: "[data-pressed]", onHost: true, disabled: ":disabled" },
  "check-box": { sel: "ui-checkbox", on: "[data-checked]" },
  "field": { sel: "ui-input > input, ui-number-input-group", focus: ":focus-within", invalid: "[aria-invalid=true]", disabled: ":disabled" },
  "title-icon": { sel: ".head ui-button > button", disabled: ":disabled" },
  "title-icon.close": { sel: ".head ui-button.close > button", disabled: ":disabled" },
  "title-box": { sel: ".head ui-button[data-mj=title-box] > button", disabled: ":disabled" },
  "combo-row": { sel: "ui-select-item", on: "[data-selected]" },
};

// the roles of buttons: the part on the ui-button, its look from the theme's element of that role
const ROLE = { "button": "button", "button.normal": "button", "button.primary": "primary", "button.danger": "danger", "button.selected": "selected" };

const bits = n => { let c = 0; for (; n; n &= n - 1) c++; return c; };
const W = s => s.split(",").map(x => `:where(${x.trim()})`).join(", ");

// a state's selector on a part: the flags it needs, and :not() the ones it must lack
function states(p, need, not) {
  const one = (f, neg) => {
    const s = f === FLAG.hover ? ":hover" : f === FLAG.press ? ":active" : f === FLAG.focus ? (p.focus || ":focus-visible")
      : f === FLAG.on ? (p.on || "[data-checked]") : f === FLAG.disabled ? (p.disabled || "[data-disabled]")
      : f === FLAG.invalid ? (p.invalid || "[data-invalid]") : f === FLAG.highlighted ? "[data-highlighted]" : f === FLAG.busy ? "[data-pending]" : "";
    return neg ? `:not(${s})` : s;
  };
  let own = "", host = "";
  for (const f of Object.values(FLAG)) {
    const put = s => { if ((f === FLAG.on && (p.within || p.onHost))) host += s; else own += s; };
    if (need & f) put(one(f, false));
    else if (not & f) put(one(f, true));
  }
  return { own, host };
}

// an image as a background: a 9-sliced sprite as a border image (its border drawn at the sprite's own pixels), else stretched
function imageCss(t, i, fill) {
  if (i == null) return "";
  if (i < 0) return "background:none;border-image:none;";
  const im = t.images[i];
  const url = `url("data:image/png;base64,${im.png}")`;
  const s = im.slice.split(" ").map(Number);
  if (s.every(v => v === 0)) return `border-image:none;background:${url} center / 100% 100% no-repeat;`;
  // drawn over the box without taking layout room (border 0); corners wider than the box shrink to fit, as CSS scales them
  return `background:none;border:0 solid transparent;` +
    `border-image:${url} ${im.slice} ${fill ? "fill" : ""} / ${s.map(v => v + "px").join(" ")} stretch;`;
}

// a colour times another, as uGUI multiplies a graphic's colour by its tint
const rgba = h => [1, 3, 5, 7].map(i => parseInt(h.substr(i, 2), 16) / 255);
const times = (a, b) => {
  const [x, y] = [rgba(a), rgba(b)];
  const [r, g, bl, al] = x.map((v, i) => v * y[i]);
  return `rgb(${Math.round(r * 255)} ${Math.round(g * 255)} ${Math.round(bl * 255)} / ${al.toFixed(3)})`;
};

// a rule's look: its sprite (with its fill and tint baked in), else its colour on the widget's own shape when the part takes
// one, its text's colour and weight, shown or not, its opacity
function lookCss(t, r, p) {
  let css = "";
  if ("image" in r) css += imageCss(t, r.image, true);
  else if (p.color && r.fill) css += `background-color:${times(r.fill, r.tint || "#ffffffff")};`;
  if (r.text) css += `color:${r.text};`;
  if ("bold" in r) css += `font-weight:${r.bold ? 700 : 400};`;
  if ("hidden" in r) css += r.hidden ? "visibility:hidden;" : "visibility:visible;";
  if ("alpha" in r) css += `opacity:${r.alpha};`;
  return css;
}

function elementCss(t, sel, e, disabledSel) {
  if (!e) return "";
  let css = `${W(sel)}{${imageCss(t, e.normal, true)}color:${e.text};}`;
  if (e.highlight != null) css += `${W(sel.split(",").map(x => x.trim() + ":hover").join(","))}{${imageCss(t, e.highlight, true)}}`;
  if (e.active != null) css += `${W(sel.split(",").map(x => x.trim() + ":active").join(","))}{${imageCss(t, e.active, true)}}`;
  if (e.disabled != null && disabledSel) css += `${W(sel.split(",").map(x => x.trim() + disabledSel).join(","))}{${imageCss(t, e.disabled, true)}}`;
  return css;
}

export function themeCss(t) {
  const c = t.colors, row = t.rowHeight, pad = t.padding, gap = t.spacing;
  const font = `"Liberation Sans", Arial, Helvetica, sans-serif`;
  let css = `:root{--mj-text:${c.text};--mj-dim:${c.dim};--mj-good:${c.good};--mj-warn:${c.warn};--mj-bad:${c.bad};--mj-caution:${c.caution};` +
    `--mj-accent:${c.accent};--mj-accent-text:${c.accentText};--mj-header:${c.header};--mj-rule:${c.rule};` +
    `--mj-font-size:${t.fontSize}px;--mj-line:${t.lineHeight || Math.round(t.fontSize * 1.3)}px;--mj-row:${row}px;--mj-pad:${pad}px;--mj-gap:${gap}px;` +
    `--mj-font:${font};--mj-header-size:${(t.fontSize * t.headerScale).toFixed(1)}px;--mj-header-case:${t.headerUpper ? "uppercase" : "none"};}`;
  // the elements: windows, buttons by role, checkboxes and their tick, fields, boxes (popovers, drop-down lists)
  const el = t.elements;
  css += elementCss(t, ".win", el.window);
  // a window's own text is the theme's (the window style's text colour is KSP's, for its own windows)
  css += `${W(".win")}{color:${c.text};}`;
  // a list's rows (list-row and its variants) are plain texts: no button sprite
  css += elementCss(t, `ui-button:not([data-mj^="list-row"]) > button, ui-select-trigger > button`, el.button, ":disabled");
  for (const [part, role] of Object.entries(ROLE))
    if (role !== "button") css += elementCss(t, `ui-button[data-mj="${part}"] > button`, el[role], ":disabled");
  css += elementCss(t, "ui-checkbox", el.toggle);
  if (el.check && el.check.normal != null) {
    const im = t.images[el.check.normal];
    css += `${W("ui-checkbox-indicator[data-checked]")}{background:url("data:image/png;base64,${im.png}") center / contain no-repeat;}`;
  }
  css += elementCss(t, "ui-input > input, ui-number-input-group", el.field);
  css += elementCss(t, ".frame, .popover, ui-select-content, ui-alert-dialog-content", el.box);
  css += `${W(".frame, .popover, ui-select-content, ui-alert-dialog-content")}{color:${c.text};}`;
  // the skin's rules, in KodeKit's precedence
  const rules = t.rules.map((r, i) => ({ r, i })).filter(x => PARTS[x.r.part] || ROLE[x.r.part])
    .sort((a, b) => bits(a.r.need) + bits(a.r.not) - (bits(b.r.need) + bits(b.r.not)) || a.i - b.i);
  for (const { r } of rules) {
    let p = PARTS[r.part];
    if (!p) p = { sel: `ui-button[data-mj="${r.part}"] > button`, disabled: ":disabled" };
    const look = lookCss(t, r, p);
    if (!look) continue;
    const { own, host } = states(p, r.need, r.not);
    const sels = p.sel.split(",").map(s => s.trim()).map(s => {
      if (!host) return s + own;
      if (p.within) return `${p.within}${host} ${s}${own}`;
      // a state on the control's root (a chip's pressed on its ui-toggle), the look on the part inside it
      const [root, ...rest] = s.split(">");
      return `${root.trim()}${host} > ${rest.join(">").trim()}${own}`;
    });
    css += `${W(sels.join(", "))}{${look}}`;
  }
  // a disabled button of any role fades as the game's plain one: a role's own rules set its look, not its fading
  const faded = t.rules.find(r => r.part === "button" && r.need === FLAG.disabled && "alpha" in r);
  if (faded) css += `${W("ui-button > button:disabled")}{opacity:${faded.alpha};}`;
  return css;
}

let sheet = null;

// applies a theme answer, replacing the last
export function applyTheme(t) {
  if (!sheet) {
    sheet = new CSSStyleSheet();
    document.adoptedStyleSheets = [...document.adoptedStyleSheets, sheet];
  }
  sheet.replaceSync(themeCss(t));
  document.documentElement.dataset.skin = t.name || "";
}
