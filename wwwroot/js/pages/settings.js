import { api } from "../api.js";
import { el, card, showError, run, SEVERITIES } from "../ui.js";

// FR-019: GET /api/settings/response-targets (IT Staff, Administrator) and PUT (Administrator)
// The reply may be an array, { items: [...] }, or { Low: 72, ... }; the same shape is sent back on save.
function normalize(data) {
  if (Array.isArray(data)) return { rows: data, wrap: null };
  if (data && typeof data === "object") {
    for (const key of ["items", "targets", "response_targets"]) {
      if (Array.isArray(data[key])) return { rows: data[key], wrap: key };
    }
    const rows = SEVERITIES.filter((s) => s in data).map((s) => ({ severity: s, hours_to_start: data[s] }));
    return { rows: rows, wrap: "__map" };
  }
  return { rows: [], wrap: null };
}

export async function settingsPage(root, ctx) {
  const admin = ctx.me.role === "Administrator";
  root.append(el("h1", null, "Response targets"));
  root.append(el("p", { class: "muted" },
    "How many hours an incident may stay Open before work must start. Past the target it is marked Overdue. Defaults: Critical 1, High 4, Medium 24 (1 business day), Low 72 (3 business days)."));

  const holder = el("div", null, el("p", { class: "loading" }, "Loading..."));
  root.append(holder);

  let parsed;
  try {
    parsed = normalize(await api("GET", "/api/settings/response-targets"));
  } catch (err) {
    holder.replaceChildren();
    showError(holder, err);
    return;
  }
  holder.replaceChildren();

  const order = (a, b) => SEVERITIES.indexOf(b.severity) - SEVERITIES.indexOf(a.severity);
  const rows = parsed.rows.slice().sort(order);
  const inputs = rows.map((r) => ({
    severity: r.severity,
    input: el("input", { type: "number", min: "1", value: r.hours_to_start, disabled: !admin })
  }));

  const table = el("table", null,
    el("thead", null, el("tr", null, el("th", null, "Severity"), el("th", null, "Hours to start work"))),
    el("tbody", null, inputs.map((r) => el("tr", null, el("td", null, r.severity), el("td", null, r.input)))));
  const box = card(null, el("div", { class: "table-wrap" }, table));

  if (admin) {
    const btn = el("button", { class: "btn primary", onclick: () => run(btn, async () => {
      const list = inputs.map((r) => {
        const hours = Number(r.input.value);
        if (!Number.isInteger(hours) || hours < 1) throw new Error("Hours must be a whole number of 1 or more.");
        return { severity: r.severity, hours_to_start: hours };
      });
      let payload;
      if (parsed.wrap === null) payload = list;
      else if (parsed.wrap === "__map") payload = Object.fromEntries(list.map((r) => [r.severity, r.hours_to_start]));
      else payload = { [parsed.wrap]: list };
      await api("PUT", "/api/settings/response-targets", payload);
    }, "Response targets saved.") }, "Save targets");
    box.append(el("div", { class: "btn-row" }, btn));
  } else {
    box.append(el("p", { class: "muted small-text" }, "Only an Administrator can change the targets."));
  }
  holder.append(box);
}
