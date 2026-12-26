import { api, qs, list, loadUsers, nameOf } from "../api.js";
import { el, card, icon, userChip, sevBadge, statusBadge, loadingState, emptyState, showError } from "../ui.js";

const SVG_NS = "http://www.w3.org/2000/svg";
const STATUS_COLORS = { Open: "#2563eb", Investigating: "#f59e0b", Resolved: "#10b981", Closed: "#64748b" };

function donutChart(title, map) {
  const entries = Object.entries(map || {});
  const total = entries.reduce((sum, [, v]) => sum + Number(v || 0), 0);
  const r = 46;
  const cx = 60;
  const cy = 60;
  const circ = 2 * Math.PI * r;

  const svg = document.createElementNS(SVG_NS, "svg");
  svg.setAttribute("width", "124");
  svg.setAttribute("height", "124");
  svg.setAttribute("viewBox", "0 0 120 120");
  svg.setAttribute("role", "img");
  svg.setAttribute("aria-label", title);

  const track = document.createElementNS(SVG_NS, "circle");
  track.setAttribute("cx", String(cx));
  track.setAttribute("cy", String(cy));
  track.setAttribute("r", String(r));
  track.setAttribute("fill", "none");
  track.setAttribute("stroke", "#e2e8f0");
  track.setAttribute("stroke-width", "14");
  svg.append(track);

  let offset = 0;
  if (total > 0) {
    for (const [key, rawVal] of entries) {
      const val = Number(rawVal || 0);
      if (val <= 0) continue;
      const seg = (val / total) * circ;
      const circle = document.createElementNS(SVG_NS, "circle");
      circle.setAttribute("cx", String(cx));
      circle.setAttribute("cy", String(cy));
      circle.setAttribute("r", String(r));
      circle.setAttribute("fill", "none");
      circle.setAttribute("stroke", STATUS_COLORS[key] || "#2563eb");
      circle.setAttribute("stroke-width", "14");
      circle.setAttribute("stroke-dasharray", seg + " " + (circ - seg));
      circle.setAttribute("stroke-dashoffset", String(-offset));
      circle.setAttribute("transform", "rotate(-90 60 60)");
      svg.append(circle);
      offset += seg;
    }
  }

  const centerNum = document.createElementNS(SVG_NS, "text");
  centerNum.setAttribute("x", String(cx));
  centerNum.setAttribute("y", "58");
  centerNum.setAttribute("text-anchor", "middle");
  centerNum.setAttribute("font-size", "20");
  centerNum.setAttribute("font-weight", "700");
  centerNum.setAttribute("fill", "#0f172a");
  centerNum.textContent = String(total);

  const centerLbl = document.createElementNS(SVG_NS, "text");
  centerLbl.setAttribute("x", String(cx));
  centerLbl.setAttribute("y", "74");
  centerLbl.setAttribute("text-anchor", "middle");
  centerLbl.setAttribute("font-size", "10");
  centerLbl.setAttribute("fill", "#64748b");
  centerLbl.textContent = "TOTAL";
  svg.append(centerNum, centerLbl);

  const legend = el("div", { class: "donut-legend" },
    entries.map(([key, rawVal]) => {
      const val = Number(rawVal || 0);
      const pct = total > 0 ? Math.round((val / total) * 100) : 0;
      return el("div", { class: "legend-item" },
        el("span", { class: "legend-swatch", style: "background:" + (STATUS_COLORS[key] || "#2563eb") }),
        el("span", null, key),
        el("span", { class: "legend-val" }, val + " ", el("span", { class: "muted", style: "font-weight:400" }, "(" + pct + "%)")));
    }));

  return card(title, el("div", { class: "donut-wrap" }, svg, legend));
}

function bars(title, map, mode) {
  const entries = Object.entries(map || {});
  const max = Math.max(1, ...entries.map((e) => Number(e[1] || 0)));
  const rows = entries.map(([key, value]) => {
    const num = Number(value || 0);
    const pct = num > 0 ? Math.max(4, Math.round((num / max) * 100)) : 0;
    let cls = "bar-fill";
    if (mode === "severity") cls += " sev-" + key.toLowerCase();
    else if (mode === "status") cls += " st-" + key.toLowerCase();
    return el("div", { class: "bar-row" },
      el("span", { class: "bar-label", title: key }, key),
      el("div", { class: "bar-track" }, el("div", { class: cls, style: "width:" + pct + "%" })),
      el("span", { class: "bar-val" }, String(num)));
  });
  return card(title, rows.length ? rows : el("p", { class: "muted small-text" }, "No data yet."));
}

function kpiCard(label, value, iconName, accent, href) {
  return el("a", { class: "stat " + (accent || ""), href: href || "/incidents" },
    el("div", { class: "stat-top" },
      el("span", { class: "lbl" }, label),
      el("span", { class: "stat-icon" }, icon(iconName, 17))),
    el("div", { class: "num" }, String(value)));
}

function incidentQueueTable(rows, users, emptyMsg) {
  if (rows.length === 0) {
    return emptyState({ iconName: "checkCircle", title: "All clear", text: emptyMsg });
  }
  const body = rows.map((r) => el("tr", {
    class: "clickable",
    onclick: (e) => { if (!e.target.closest("a")) location.href = "/incidents/" + r.incident_id; }
  },
    el("td", null, el("a", { class: "id-link", href: "/incidents/" + r.incident_id }, "#" + r.incident_id)),
    el("td", null, r.type),
    el("td", null, sevBadge(r.severity)),
    el("td", null, statusBadge(r.status)),
    el("td", null, userChip(nameOf(users, r.assigned_to)))));

  return el("div", { class: "table-wrap" }, el("table", null,
    el("thead", null, el("tr", null,
      el("th", null, "ID"), el("th", null, "Type"), el("th", null, "Severity"), el("th", null, "Status"), el("th", null, "Assignee"))),
    el("tbody", null, body)));
}

export async function dashboardPage(root, ctx) {
  const firstName = (ctx.me.full_name || "there").split(/\s+/)[0];
  root.append(el("div", { class: "page-header" },
    el("div", null,
      el("h1", null, "Security overview"),
      el("p", { class: "page-subtitle" }, "Welcome back, " + firstName + ". Monitor active threats, response targets, and pending closure reviews.")),
    el("div", { class: "header-actions" },
      el("a", { class: "btn", href: "/incidents" }, icon("list", 15), "All incidents"),
      el("a", { class: "btn primary", href: "/incidents/new" }, icon("plus", 15), "Report incident"))));

  const holder = el("div", null, loadingState("Loading dashboard metrics..."));
  root.append(holder);

  try {
    const isAdmin = ctx.me.role === "Administrator";
    const [summary, overdue, waiting, mine, users] = await Promise.all([
      api("GET", "/api/dashboard/summary"),
      api("GET", "/api/incidents" + qs({ overdue: "true", page_size: 1 })).catch(() => null),
      isAdmin ? api("GET", "/api/incidents" + qs({ status: "Resolved", page_size: 8 })).catch(() => null) : Promise.resolve(null),
      api("GET", "/api/incidents" + qs({ assigned_to: ctx.me.user_id, page_size: 100 })).catch(() => null),
      loadUsers()
    ]);

    holder.replaceChildren();
    const status = summary.by_status || {};
    const totalAll = summary.total !== undefined ? summary.total : Object.values(status).reduce((a, b) => a + b, 0);
    const overdueCount = overdue ? overdue.total : 0;

    holder.append(el("div", { class: "stats" },
      kpiCard("All incidents", totalAll, "list", "", "/incidents"),
      kpiCard("Open", status.Open || 0, "inbox", "accent-blue", "/incidents?status=Open"),
      kpiCard("Investigating", status.Investigating || 0, "activity", "accent-warn", "/incidents?status=Investigating"),
      kpiCard("Waiting review", status.Resolved || 0, "clipboardCheck", "accent-ok", "/incidents?status=Resolved"),
      kpiCard("Closed", status.Closed || 0, "checkCircle", "", "/incidents?status=Closed"),
      kpiCard("Overdue", overdue ? overdueCount : "-", "alertTriangle", overdueCount > 0 ? "accent-bad" : "", "/incidents?overdue=true")));

    holder.append(el("div", { class: "grid grid-2" },
      donutChart("Incidents by status", summary.by_status),
      bars("Incidents by severity", summary.by_severity, "severity"),
      bars("Incidents by type", summary.by_type),
      bars("Resolution outcomes (includes false alarms)", summary.by_outcome)));

    const lists = el("div", { class: "grid grid-2" });
    if (isAdmin) {
      const rows = waiting ? list(waiting) : [];
      const closureCard = el("section", { class: "card card-flush" },
        el("div", { class: "card-header" },
          el("h2", null, icon("clipboardCheck", 17), "Waiting for closure review"),
          el("a", { class: "btn small", href: "/incidents?status=Resolved" }, "View all")),
        incidentQueueTable(rows, users, "No resolved incidents are waiting for closure review."));
      lists.append(closureCard);
    }

    const active = (mine ? list(mine) : []).filter((r) => r.status === "Open" || r.status === "Investigating");
    const myCard = el("section", { class: "card card-flush" },
      el("div", { class: "card-header" },
        el("h2", null, icon("userCheck", 17), "My active assignments"),
        el("a", { class: "btn small", href: "/incidents?assigned_to=" + ctx.me.user_id }, "View all")),
      incidentQueueTable(active, users, "You have no open or investigating incidents assigned."));
    lists.append(myCard);

    holder.append(lists);
  } catch (err) {
    holder.replaceChildren();
    showError(holder, err);
  }
}
