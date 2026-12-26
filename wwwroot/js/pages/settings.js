import { api } from "../api.js";
import { el, card, icon, sevBadge, alertBox, loadingState, showError, run, SEVERITIES } from "../ui.js";

const DEFAULTS_DESC = {
  Critical: "Default: 1 hour — Active breaches or major outages",
  High: "Default: 4 hours — Compromised accounts or targeted threats",
  Medium: "Default: 24 hours (1 business day) — Suspicious emails or alerts",
  Low: "Default: 72 hours (3 business days) — Minor policy or hygiene issues"
};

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
  root.append(el("div", { class: "page-header" },
    el("div", null,
      el("h1", null, "Response targets"),
      el("p", { class: "page-subtitle" }, "Configure how many hours an Open incident can wait before work must start. Past this target, incidents are marked Overdue."))));

  if (!admin) {
    root.append(alertBox("info", "Read-only view. Only an Administrator can change response targets."));
  }

  const holder = el("div", null, loadingState("Loading response targets..."));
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
    input: el("input", { type: "number", min: "1", value: r.hours_to_start, disabled: !admin, "aria-label": r.severity + " hours to start" })
  }));

  const slaGrid = el("div", { class: "sla-grid" },
    inputs.map((r) => el("div", { class: "sla-card" },
      el("div", null, sevBadge(r.severity)),
      el("div", { class: "sla-input-row" }, r.input, el("span", { class: "muted small-text" }, "hours")),
      el("div", { class: "muted small-text" }, DEFAULTS_DESC[r.severity] || ""))));

  const box = card("Time-to-start targets by severity", slaGrid);

  if (admin) {
    const saveBtn = el("button", {
      type: "button",
      class: "btn primary",
      onclick: () => run(saveBtn, async () => {
        const listData = inputs.map((r) => {
          const hours = Number(r.input.value);
          if (!Number.isInteger(hours) || hours < 1) throw new Error("Hours for " + r.severity + " must be a whole number of 1 or more.");
          return { severity: r.severity, hours_to_start: hours };
        });
        let payload;
        if (parsed.wrap === null) payload = listData;
        else if (parsed.wrap === "__map") payload = Object.fromEntries(listData.map((r) => [r.severity, r.hours_to_start]));
        else payload = { [parsed.wrap]: listData };
        await api("PUT", "/api/settings/response-targets", payload);
      }, "Response targets saved.")
    }, icon("check", 15), "Save targets");
    box.append(el("div", { class: "btn-row", style: "margin-top:1.15rem" }, saveBtn));
  }

  holder.append(box);
}
