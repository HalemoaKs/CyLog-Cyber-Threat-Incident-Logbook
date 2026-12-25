// Shared UI primitives, Lucide-style SVG icons, avatars, modals, and safe DOM helpers.
// Text is always inserted as text nodes (never innerHTML for user data) to prevent XSS.

export const TYPES = ["Phishing", "Malware", "Unauthorized Access", "Data Loss or Leak", "Lost or Stolen Device", "Password Compromise", "Other"];
export const SEVERITIES = ["Low", "Medium", "High", "Critical"];
export const STATUSES = ["Open", "Investigating", "Resolved", "Closed"];
export const OUTCOMES = ["Fixed", "Mitigated", "Escalated", "Accepted Risk", "False Alarm", "Duplicate"];
export const ROLES = ["Reporter", "IT Staff", "Administrator"];

const SVG_NS = "http://www.w3.org/2000/svg";

const ICONS = {
  shield: '<path d="M12 22s8-4 8-10V5l-8-3-8 3v7c0 6 8 10 8 10z"/><path d="m9 12 2 2 4-4"/>',
  dashboard: '<rect x="3" y="3" width="7" height="9" rx="1"/><rect x="14" y="3" width="7" height="5" rx="1"/><rect x="14" y="12" width="7" height="9" rx="1"/><rect x="3" y="16" width="7" height="5" rx="1"/>',
  list: '<line x1="8" y1="6" x2="21" y2="6"/><line x1="8" y1="12" x2="21" y2="12"/><line x1="8" y1="18" x2="21" y2="18"/><line x1="3" y1="6" x2="3.01" y2="6"/><line x1="3" y1="12" x2="3.01" y2="12"/><line x1="3" y1="18" x2="3.01" y2="18"/>',
  plus: '<line x1="12" y1="5" x2="12" y2="19"/><line x1="5" y1="12" x2="19" y2="12"/>',
  mail: '<rect x="2" y="4" width="20" height="16" rx="2"/><path d="m22 7-8.97 5.7a1.94 1.94 0 0 1-2.06 0L2 7"/>',
  bell: '<path d="M6 8a6 6 0 0 1 12 0c0 7 3 9 3 9H3s3-2 3-9"/><path d="M10.3 21a1.94 1.94 0 0 0 3.4 0"/>',
  users: '<path d="M16 21v-2a4 4 0 0 0-4-4H6a4 4 0 0 0-4 4v2"/><circle cx="9" cy="7" r="4"/><path d="M22 21v-2a4 4 0 0 0-3-3.87"/><path d="M16 3.13a4 4 0 0 1 0 7.75"/>',
  clock: '<circle cx="12" cy="12" r="10"/><polyline points="12 6 12 12 16 14"/>',
  settings: '<circle cx="12" cy="12" r="3"/><path d="M19.4 15a1.65 1.65 0 0 0 .33 1.82l.06.06a2 2 0 1 1-2.83 2.83l-.06-.06a1.65 1.65 0 0 0-1.82-.33 1.65 1.65 0 0 0-1 1.51V21a2 2 0 0 1-4 0v-.09A1.65 1.65 0 0 0 9 19.4a1.65 1.65 0 0 0-1.82.33l-.06.06a2 2 0 1 1-2.83-2.83l.06-.06a1.65 1.65 0 0 0 .33-1.82 1.65 1.65 0 0 0-1.51-1H3a2 2 0 0 1 0-4h.09A1.65 1.65 0 0 0 4.6 9a1.65 1.65 0 0 0-.33-1.82l-.06-.06a2 2 0 1 1 2.83-2.83l.06.06a1.65 1.65 0 0 0 1.82.33H9a1.65 1.65 0 0 0 1-1.51V3a2 2 0 0 1 4 0v.09a1.65 1.65 0 0 0 1 1.51 1.65 1.65 0 0 0 1.82-.33l.06-.06a2 2 0 1 1 2.83 2.83l-.06.06a1.65 1.65 0 0 0-.33 1.82V9a1.65 1.65 0 0 0 1.51 1H21a2 2 0 0 1 0 4h-.09a1.65 1.65 0 0 0-1.51 1z"/>',
  logout: '<path d="M9 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h4"/><polyline points="16 17 21 12 16 7"/><line x1="21" y1="12" x2="9" y2="12"/>',
  filter: '<polygon points="22 3 2 3 10 12.46 10 19 14 21 14 12.46 22 3"/>',
  download: '<path d="M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4"/><polyline points="7 10 12 15 17 10"/><line x1="12" y1="15" x2="12" y2="3"/>',
  check: '<polyline points="20 6 9 17 4 12"/>',
  checkCircle: '<path d="M22 11.08V12a10 10 0 1 1-5.93-9.14"/><polyline points="22 4 12 14.01 9 11.01"/>',
  alertTriangle: '<path d="m21.73 18-8-14a2 2 0 0 0-3.48 0l-8 14A2 2 0 0 0 4 21h16a2 2 0 0 0 1.73-3Z"/><line x1="12" y1="9" x2="12" y2="13"/><line x1="12" y1="17" x2="12.01" y2="17"/>',
  x: '<line x1="18" y1="6" x2="6" y2="18"/><line x1="6" y1="6" x2="18" y2="18"/>',
  xCircle: '<circle cx="12" cy="12" r="10"/><line x1="15" y1="9" x2="9" y2="15"/><line x1="9" y1="9" x2="15" y2="15"/>',
  chevronRight: '<polyline points="9 18 15 12 9 6"/>',
  chevronDown: '<polyline points="6 9 12 15 18 9"/>',
  eye: '<path d="M1 12s4-8 11-8 11 8 11 8-4 8-11 8-11-8-11-8z"/><circle cx="12" cy="12" r="3"/>',
  eyeOff: '<path d="M17.94 17.94A10.07 10.07 0 0 1 12 20c-7 0-11-8-11-8a18.45 18.45 0 0 1 5.06-5.94"/><path d="M9.9 4.24A9.12 9.12 0 0 1 12 4c7 0 11 8 11 8a18.5 18.5 0 0 1-2.16 3.19"/><line x1="1" y1="1" x2="23" y2="23"/>',
  menu: '<line x1="3" y1="12" x2="21" y2="12"/><line x1="3" y1="6" x2="21" y2="6"/><line x1="3" y1="18" x2="21" y2="18"/>',
  lock: '<rect x="3" y="11" width="18" height="11" rx="2" ry="2"/><path d="M7 11V7a5 5 0 0 1 10 0v4"/>',
  info: '<circle cx="12" cy="12" r="10"/><line x1="12" y1="16" x2="12" y2="12"/><line x1="12" y1="8" x2="12.01" y2="8"/>',
  arrowLeft: '<line x1="19" y1="12" x2="5" y2="12"/><polyline points="12 19 5 12 12 5"/>',
  history: '<path d="M3 12a9 9 0 1 0 9-9 9.75 9.75 0 0 0-6.74 2.74L3 8"/><path d="M3 3v5h5"/><path d="M12 7v5l4 2"/>',
  messageSquare: '<path d="M21 15a2 2 0 0 1-2 2H7l-4 4V5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2z"/>',
  clipboardCheck: '<rect x="8" y="2" width="8" height="4" rx="1" ry="1"/><path d="M16 4h2a2 2 0 0 1 2 2v14a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2h2"/><path d="m9 14 2 2 4-4"/>',
  userCheck: '<path d="M16 21v-2a4 4 0 0 0-4-4H5a4 4 0 0 0-4 4v2"/><circle cx="8.5" cy="7" r="4"/><polyline points="17 11 19 13 23 9"/>',
  activity: '<polyline points="22 12 18 12 15 21 9 3 6 12 2 12"/>',
  inbox: '<polyline points="22 12 16 12 14 15 10 15 8 12 2 12"/><path d="M5.45 5.11 2 12v6a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2v-6l-3.45-6.89A2 2 0 0 0 16.76 4H7.24a2 2 0 0 0-1.79 1.11z"/>',
  fileText: '<path d="M14 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V8z"/><polyline points="14 2 14 8 20 8"/><line x1="16" y1="13" x2="8" y2="13"/><line x1="16" y1="17" x2="8" y2="17"/>'
};

export function icon(name, size) {
  const px = size || 16;
  const wrap = document.createElement("span");
  wrap.className = "icon";
  wrap.setAttribute("aria-hidden", "true");
  const svg = document.createElementNS(SVG_NS, "svg");
  svg.setAttribute("width", String(px));
  svg.setAttribute("height", String(px));
  svg.setAttribute("viewBox", "0 0 24 24");
  svg.setAttribute("fill", "none");
  svg.setAttribute("stroke", "currentColor");
  svg.setAttribute("stroke-width", "2");
  svg.setAttribute("stroke-linecap", "round");
  svg.setAttribute("stroke-linejoin", "round");
  // Static, trusted SVG icon paths defined above (never user input)
  svg.innerHTML = ICONS[name] || ICONS.info;
  wrap.append(svg);
  return wrap;
}

export function brandLogo(size) {
  const px = size || 36;
  return el("span", { class: "brand-mark" },
    el("img", { src: "/images/cylog-logo.svg", width: px, height: px, alt: "CyLog logo" }));
}

export function el(tag, attrs, ...kids) {
  const node = document.createElement(tag);
  let value;
  let hasValue = false;
  if (attrs) {
    for (const [key, val] of Object.entries(attrs)) {
      if (val === null || val === undefined || val === false) continue;
      if (key === "class") node.className = val;
      else if (key === "value") { value = val; hasValue = true; }
      else if (key.startsWith("on") && typeof val === "function") node.addEventListener(key.slice(2), val);
      else if (key === "checked" || key === "disabled" || key === "required" || key === "selected") node[key] = true;
      else if (val === true) node.setAttribute(key, "");
      else node.setAttribute(key, String(val));
    }
  }
  append(node, kids);
  if (hasValue) node.value = String(value);
  return node;
}

function append(node, kids) {
  for (const kid of kids.flat(Infinity)) {
    if (kid === null || kid === undefined || kid === false) continue;
    node.append(kid instanceof Node ? kid : document.createTextNode(String(kid)));
  }
}

export function clear(node) {
  while (node.firstChild) node.removeChild(node.firstChild);
}

export function select(options, opts) {
  const o = opts || {};
  const node = el("select", { id: o.id, name: o.name, disabled: o.disabled, "aria-label": o.ariaLabel });
  if (o.placeholder !== undefined) node.append(el("option", { value: "" }, o.placeholder));
  for (const item of options) {
    const val = typeof item === "object" ? item.value : item;
    const label = typeof item === "object" ? item.label : item;
    node.append(el("option", { value: String(val) }, label));
  }
  if (o.value !== undefined && o.value !== null) node.value = String(o.value);
  return node;
}

export function field(label, control, hint, labelRight) {
  return el("label", { class: "field" },
    el("span", { class: "label" }, el("span", null, label), labelRight || null),
    control,
    hint ? (hint instanceof Node ? hint : el("small", { class: "hint" }, hint)) : null);
}

export function setFieldError(control, message) {
  if (!control) return;
  const wrap = control.closest(".field");
  if (!wrap) return;
  const prev = wrap.querySelector(".field-error");
  if (prev) prev.remove();
  if (message) {
    control.classList.add("is-invalid");
    wrap.append(el("small", { class: "field-error", role: "alert" }, message));
  } else {
    control.classList.remove("is-invalid");
  }
}

export function clearFormErrors(form) {
  if (!form) return;
  form.querySelectorAll(".is-invalid").forEach((n) => n.classList.remove("is-invalid"));
  form.querySelectorAll(".field-error").forEach((n) => n.remove());
}

export function passwordInput(attrs) {
  const input = el("input", { type: "password", ...attrs });
  let visible = false;
  const toggleBtn = el("button", {
    type: "button",
    class: "input-eye-btn",
    "aria-label": "Show password",
    title: "Show password",
    onclick: () => {
      visible = !visible;
      input.type = visible ? "text" : "password";
      toggleBtn.replaceChildren(icon(visible ? "eyeOff" : "eye", 16));
      toggleBtn.setAttribute("aria-label", visible ? "Hide password" : "Show password");
    }
  }, icon("eye", 16));
  const wrap = el("div", { class: "input-password-wrap" }, input, toggleBtn);
  wrap.input = input;
  return wrap;
}

export function card(title, ...kids) {
  return el("section", { class: "card" }, title ? el("h2", null, title) : null, kids);
}

const AVATAR_COLORS = ["#2563eb", "#0891b2", "#059669", "#7c3aed", "#d97706", "#db2777", "#4f46e5", "#0f766e"];
const AVATAR_FONT = 'Inter, system-ui, -apple-system, "Segoe UI", Roboto, Arial, sans-serif';
const AVATAR_VIEWBOX = 40;
const AVATAR_CENTER = AVATAR_VIEWBOX / 2;
const avatarMetricsCache = new Map();
let avatarMeasureCtx = null;

// Unified SVG avatar boilerplate: measures the exact glyph ink bounds of any initials
// so every user profile badge is optically centered with identical proportions at every size.
function measureAvatarInitials(initials) {
  if (avatarMetricsCache.has(initials)) return avatarMetricsCache.get(initials);
  let fontSize = 16;
  let x = AVATAR_CENTER;
  let y = AVATAR_CENTER + 5.75;

  try {
    if (!avatarMeasureCtx) {
      const canvas = document.createElement("canvas");
      avatarMeasureCtx = canvas.getContext("2d");
    }
    if (avatarMeasureCtx) {
      const measure = (fs) => {
        avatarMeasureCtx.font = "700 " + fs + "px " + AVATAR_FONT;
        avatarMeasureCtx.textAlign = "center";
        avatarMeasureCtx.textBaseline = "alphabetic";
        return avatarMeasureCtx.measureText(initials);
      };
      let m = measure(fontSize);
      const inkW = (m.actualBoundingBoxLeft || 0) + (m.actualBoundingBoxRight || 0);
      if (inkW > 25) {
        fontSize = +(fontSize * (25 / inkW)).toFixed(2);
        m = measure(fontSize);
      }
      const ascent = m.actualBoundingBoxAscent;
      const descent = m.actualBoundingBoxDescent || 0;
      const left = m.actualBoundingBoxLeft;
      const right = m.actualBoundingBoxRight;
      if (ascent > 0 && right !== undefined && left !== undefined) {
        x = +(AVATAR_CENTER - (right - left) / 2).toFixed(2);
        y = +(AVATAR_CENTER + (ascent - descent) / 2).toFixed(2);
      }
    }
  } catch (e) {
    // Keep geometric fallback when canvas measurement is unavailable
  }

  const metrics = { fontSize, x, y };
  avatarMetricsCache.set(initials, metrics);
  return metrics;
}

function applyAvatarMetrics(textNode, initials) {
  const { fontSize, x, y } = measureAvatarInitials(initials);
  textNode.setAttribute("x", String(x));
  textNode.setAttribute("y", String(y));
  textNode.setAttribute("font-size", String(fontSize));
}

if (typeof document !== "undefined" && document.fonts && document.fonts.ready) {
  document.fonts.ready.then(() => {
    avatarMetricsCache.clear();
    document.querySelectorAll("svg.avatar-svg text[data-initials]").forEach((node) => {
      applyAvatarMetrics(node, node.getAttribute("data-initials") || "");
    });
  });
}

export function avatar(name, size) {
  const text = String(name || "?").trim();
  const parts = text.split(/\s+/).filter(Boolean);
  const initials = parts.length >= 2
    ? (parts[0][0] + parts[parts.length - 1][0]).toUpperCase()
    : text.slice(0, 2).toUpperCase();
  let hash = 0;
  for (let i = 0; i < text.length; i++) hash = (hash * 31 + text.charCodeAt(i)) >>> 0;
  const bg = AVATAR_COLORS[hash % AVATAR_COLORS.length];

  const svg = document.createElementNS(SVG_NS, "svg");
  svg.setAttribute("class", "avatar-svg");
  svg.setAttribute("viewBox", "0 0 40 40");
  svg.setAttribute("aria-hidden", "true");

  const circle = document.createElementNS(SVG_NS, "circle");
  circle.setAttribute("cx", String(AVATAR_CENTER));
  circle.setAttribute("cy", String(AVATAR_CENTER));
  circle.setAttribute("r", String(AVATAR_CENTER));
  circle.setAttribute("fill", bg);

  const label = document.createElementNS(SVG_NS, "text");
  label.setAttribute("text-anchor", "middle");
  label.setAttribute("fill", "#ffffff");
  label.setAttribute("font-family", AVATAR_FONT);
  label.setAttribute("font-weight", "700");
  label.setAttribute("data-initials", initials);
  label.textContent = initials;
  applyAvatarMetrics(label, initials);

  svg.append(circle, label);
  return el("span", {
    class: "avatar" + (size ? " " + size : ""),
    title: text,
    role: "img",
    "aria-label": text
  }, svg);
}

export function userChip(name, size) {
  if (!name || name === "-") return el("span", { class: "muted" }, "Unassigned");
  return el("span", { class: "user-chip" }, avatar(name, size || "sm"), el("span", null, name));
}

function slug(text) {
  return String(text || "").toLowerCase().replace(/[^a-z]+/g, "-");
}

export function badge(text, cls, iconName) {
  return el("span", { class: "badge " + (cls || "") }, iconName ? icon(iconName, 12) : null, text);
}
export function sevBadge(severity) {
  const s = slug(severity);
  const dot = el("span", { class: "sev-dot " + s });
  return el("span", { class: "badge sev-" + s }, dot, severity);
}
export function statusBadge(status) {
  return badge(status, "st-" + slug(status));
}

export function fmtDateTime(iso) {
  if (!iso) return "-";
  const date = new Date(iso);
  if (isNaN(date.getTime())) return String(iso);
  return date.toLocaleString("en-PH", { timeZone: "Asia/Manila", dateStyle: "medium", timeStyle: "short" });
}

export function fmtRelative(iso) {
  if (!iso) return "-";
  const date = new Date(iso);
  if (isNaN(date.getTime())) return String(iso);
  const diffSec = Math.round((Date.now() - date.getTime()) / 1000);
  if (diffSec < 60) return "Just now";
  if (diffSec < 3600) return Math.floor(diffSec / 60) + "m ago";
  if (diffSec < 86400) return Math.floor(diffSec / 3600) + "h ago";
  if (diffSec < 172800) return "Yesterday";
  if (diffSec < 604800) return Math.floor(diffSec / 86400) + "d ago";
  return date.toLocaleDateString("en-PH", { timeZone: "Asia/Manila", month: "short", day: "numeric", year: "numeric" });
}

export function timeTag(iso) {
  if (!iso) return el("span", { class: "muted" }, "-");
  return el("time", { datetime: iso, title: fmtDateTime(iso) }, fmtRelative(iso));
}

export function today() {
  return new Date(Date.now() + 8 * 3600 * 1000).toISOString().slice(0, 10);
}

export function alertBox(kind, ...kids) {
  const iconMap = { error: "xCircle", ok: "checkCircle", warn: "alertTriangle", info: "info" };
  return el("div", { class: "alert " + (kind || "info"), role: kind === "error" ? "alert" : "status" },
    icon(iconMap[kind] || "info", 18),
    el("div", { class: "alert-body" }, kids));
}

export function emptyState({ iconName, title, text, actionHref, actionLabel }) {
  return el("div", { class: "empty-state" },
    el("div", { class: "empty-icon" }, icon(iconName || "inbox", 22)),
    el("h3", null, title || "Nothing here yet"),
    text ? el("p", null, text) : null,
    actionHref && actionLabel ? el("a", { class: "btn primary small", href: actionHref }, icon("plus", 14), actionLabel) : null);
}

export function loadingState(text) {
  return el("div", { class: "loading" }, el("span", { class: "spinner" }), el("span", null, text || "Loading..."));
}

export function toast(message, kind) {
  const box = document.getElementById("toasts");
  if (!box) return;
  const iconName = kind === "ok" ? "checkCircle" : kind === "error" ? "alertTriangle" : "info";
  const node = el("div", { class: "toast " + (kind || ""), role: kind === "error" ? "alert" : "status" },
    icon(iconName, 16),
    el("span", null, message),
    el("button", { type: "button", class: "toast-close", "aria-label": "Dismiss", onclick: () => node.remove() }, icon("x", 14)));
  box.append(node);
  setTimeout(() => node.remove(), kind === "error" ? 6500 : 4200);
}

export function showError(container, err) {
  const message = err && err.message ? err.message : String(err);
  container.append(alertBox("error", message));
}

export function pager(page, pageSize, total, onChange) {
  const pages = Math.max(1, Math.ceil(total / pageSize));
  const from = total === 0 ? 0 : (page - 1) * pageSize + 1;
  const to = Math.min(total, page * pageSize);
  return el("div", { class: "pager" },
    el("span", null, "Showing " + from + "–" + to + " of " + total),
    el("div", { class: "inline" },
      el("button", { type: "button", class: "btn small", disabled: page <= 1, onclick: () => onChange(page - 1) }, "Previous"),
      el("span", { class: "small-text" }, "Page " + page + " of " + pages),
      el("button", { type: "button", class: "btn small", disabled: page >= pages, onclick: () => onChange(page + 1) }, "Next")));
}

// Accessible confirmation modal (supports optional required text input, e.g. return reason)
export function confirmModal({ title, message, confirmText, confirmKind, requireInput, inputLabel, inputPlaceholder }) {
  return new Promise((resolve) => {
    const input = requireInput ? el("textarea", { placeholder: inputPlaceholder || "", style: "min-height:76px" }) : null;
    const errBox = el("div");

    function close(result) {
      document.removeEventListener("keydown", onKey);
      backdrop.remove();
      resolve(result);
    }
    function onKey(e) {
      if (e.key === "Escape") close(null);
    }

    const confirmBtn = el("button", {
      type: "button",
      class: "btn " + (confirmKind || "primary"),
      onclick: () => {
        if (requireInput) {
          const val = input.value.trim();
          if (!val) {
            errBox.replaceChildren(el("small", { class: "field-error" }, "This field is required."));
            input.classList.add("is-invalid");
            input.focus();
            return;
          }
          close(val);
        } else {
          close(true);
        }
      }
    }, confirmText || "Confirm");

    const backdrop = el("div", { class: "modal-backdrop", onclick: (e) => { if (e.target === backdrop) close(null); } },
      el("div", { class: "modal", role: "dialog", "aria-modal": "true" },
        el("div", { class: "modal-header" },
          el("h2", null, title || "Confirm action"),
          el("button", { type: "button", class: "icon-btn", "aria-label": "Close", onclick: () => close(null) }, icon("x", 16))),
        el("div", { class: "modal-body" },
          message ? el("p", null, message) : null,
          requireInput ? field(inputLabel || "Reason", input) : null,
          errBox),
        el("div", { class: "modal-footer" },
          el("button", { type: "button", class: "btn", onclick: () => close(null) }, "Cancel"),
          confirmBtn)));

    document.addEventListener("keydown", onKey);
    document.body.append(backdrop);
    (input || confirmBtn).focus();
  });
}

// Disables a button while an action runs, shows a toast, then runs "after"
export async function run(button, action, okMessage, after) {
  if (button) button.disabled = true;
  try {
    const res = await action();
    if (okMessage) toast(typeof okMessage === "function" ? okMessage(res) : okMessage, "ok");
    if (after) await after(res);
    return res;
  } catch (err) {
    toast(err && err.message ? err.message : String(err), "error");
  } finally {
    if (button) button.disabled = false;
  }
}
