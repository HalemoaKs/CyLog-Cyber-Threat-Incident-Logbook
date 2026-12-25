// Small helpers to build the page. Text is always added as text (never as HTML),
// so incident data can not inject scripts.

export const TYPES = ["Phishing", "Malware", "Unauthorized Access", "Data Loss or Leak", "Lost or Stolen Device", "Password Compromise", "Other"];
export const SEVERITIES = ["Low", "Medium", "High", "Critical"];
export const STATUSES = ["Open", "Investigating", "Resolved", "Closed"];
export const OUTCOMES = ["Fixed", "Mitigated", "Escalated", "Accepted Risk", "False Alarm", "Duplicate"];
export const ROLES = ["Reporter", "IT Staff", "Administrator"];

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
  if (hasValue) node.value = String(value); // after the options exist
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
  const node = el("select", { id: o.id, name: o.name });
  if (o.placeholder !== undefined) node.append(el("option", { value: "" }, o.placeholder));
  for (const item of options) {
    const val = typeof item === "object" ? item.value : item;
    const label = typeof item === "object" ? item.label : item;
    node.append(el("option", { value: String(val) }, label));
  }
  if (o.value !== undefined && o.value !== null) node.value = String(o.value);
  return node;
}

export function field(label, control, hint) {
  return el("label", { class: "field" },
    el("span", { class: "label" }, label),
    control,
    hint ? el("small", null, hint) : null);
}

export function card(title, ...kids) {
  return el("section", { class: "card" }, title ? el("h2", null, title) : null, kids);
}

function slug(text) {
  return String(text || "").toLowerCase().replace(/[^a-z]+/g, "-");
}

export function badge(text, cls) {
  return el("span", { class: "badge " + (cls || "") }, text);
}
export function sevBadge(severity) {
  return badge(severity, "sev-" + slug(severity));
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

export function today() {
  // today's date in Philippine time, as YYYY-MM-DD
  return new Date(Date.now() + 8 * 3600 * 1000).toISOString().slice(0, 10);
}

export function toast(message, kind) {
  const box = document.getElementById("toasts");
  if (!box) return;
  const node = el("div", { class: "toast " + (kind || "") }, message);
  box.append(node);
  setTimeout(() => node.remove(), 4500);
}

export function showError(container, err) {
  const message = err && err.message ? err.message : String(err);
  container.append(el("div", { class: "alert error" }, message));
}

export function pager(page, pageSize, total, onChange) {
  const pages = Math.max(1, Math.ceil(total / pageSize));
  return el("div", { class: "pager" },
    el("button", { class: "btn small", disabled: page <= 1, onclick: () => onChange(page - 1) }, "Previous"),
    el("span", null, "Page " + page + " of " + pages + " - " + total + " total"),
    el("button", { class: "btn small", disabled: page >= pages, onclick: () => onChange(page + 1) }, "Next"));
}

// disables a button while an action runs, shows a toast, then runs "after"
export async function run(button, action, okMessage, after) {
  if (button) button.disabled = true;
  try {
    await action();
    if (okMessage) toast(okMessage, "ok");
    if (after) await after();
  } catch (err) {
    toast(err && err.message ? err.message : String(err), "error");
  } finally {
    if (button) button.disabled = false;
  }
}
