import { api, qs, list, loadUsers, nameOf } from "../api.js";
import { el, card, sevBadge, statusBadge, showError } from "../ui.js";

function bars(title, map, colored) {
  const entries = Object.entries(map || {});
  const max = Math.max(1, ...entries.map((e) => Number(e[1])));
  const rows = entries.map(([key, value]) => {
    const pct = Math.round((Number(value) / max) * 100);
    const cls = colored ? "bar-fill sev-" + key.toLowerCase() : "bar-fill";
    return el("div", { class: "bar-row" },
      el("span", { class: "bar-label" }, key),
      el("div", { class: "bar-track" }, el("div", { class: cls, style: "width:" + pct + "%" })),
      el("span", { class: "bar-val" }, String(value)));
  });
  return card(title, rows);
}

function stat(label, value, extra) {
  return el("div", { class: "stat " + (extra || "") }, el("div", { class: "num" }, String(value)), el("div", { class: "lbl" }, label));
}

function incidentTable(rows, users) {
  if (rows.length === 0) return el("p", { class: "muted" }, "Nothing here.");
  const body = rows.map((r) => el("tr", { class: "clickable", onclick: () => { location.href = "/incidents/" + r.incident_id; } },
    el("td", null, "#" + r.incident_id),
    el("td", null, r.type),
    el("td", null, sevBadge(r.severity)),
    el("td", null, statusBadge(r.status)),
    el("td", null, nameOf(users, r.assigned_to))));
  return el("div", { class: "table-wrap" }, el("table", null,
    el("thead", null, el("tr", null, el("th", null, "ID"), el("th", null, "Type"), el("th", null, "Severity"), el("th", null, "Status"), el("th", null, "Assigned to"))),
    el("tbody", null, body)));
}

export async function dashboardPage(root, ctx) {
  root.append(el("h1", null, "Dashboard"));
  const holder = el("div", null, el("p", { class: "loading" }, "Loading..."));
  root.append(holder);

  try {
    const isAdmin = ctx.me.role === "Administrator";
    const [summary, overdue, waiting, mine, users] = await Promise.all([
      // FR-012
      api("GET", "/api/dashboard/summary"),
      // FR-008 + FR-019 filter
      api("GET", "/api/incidents" + qs({ overdue: "true", page_size: 1 })).catch(() => null),
      isAdmin ? api("GET", "/api/incidents" + qs({ status: "Resolved", page_size: 10 })).catch(() => null) : Promise.resolve(null),
      api("GET", "/api/incidents" + qs({ assigned_to: ctx.me.user_id, page_size: 100 })).catch(() => null),
      loadUsers()
    ]);

    holder.replaceChildren();
    const status = summary.by_status || {};
    holder.append(el("div", { class: "stats" },
      stat("All incidents", summary.total !== undefined ? summary.total : Object.values(status).reduce((a, b) => a + b, 0)),
      stat("Open", status.Open || 0),
      stat("Investigating", status.Investigating || 0),
      stat("Resolved (waiting)", status.Resolved || 0),
      stat("Closed", status.Closed || 0),
      stat("Overdue", overdue ? overdue.total : "-", overdue && overdue.total > 0 ? "alert-stat" : "")));

    holder.append(el("div", { class: "grid grid-2" },
      bars("By status", summary.by_status, false),
      bars("By severity", summary.by_severity, true),
      bars("By type", summary.by_type, false),
      bars("By resolution outcome (includes false alarms)", summary.by_outcome, false)));

    const lists = el("div", { class: "grid grid-2" });
    if (isAdmin) {
      const rows = waiting ? list(waiting) : [];
      lists.append(card("Waiting for closure review",
        incidentTable(rows, users),
        el("div", { class: "btn-row" }, el("a", { class: "btn small", href: "/incidents?status=Resolved" }, "See all resolved"))));
    }
    const active = (mine ? list(mine) : []).filter((r) => r.status === "Open" || r.status === "Investigating");
    lists.append(card("My active incidents", incidentTable(active, users)));
    holder.append(lists);
  } catch (err) {
    holder.replaceChildren();
    showError(holder, err);
  }
}
