import { api, qs, list, loadUsers, nameOf, downloadCsv, isStaff } from "../api.js";
import { el, field, select, card, icon, userChip, badge, sevBadge, statusBadge, pager, loadingState, emptyState, showError, toast, run, TYPES, SEVERITIES, STATUSES, OUTCOMES } from "../ui.js";

const FILTER_KEYS = ["type", "status", "severity", "assigned_to", "date_from", "date_to", "phishing_label", "overdue", "resolution_outcome", "sort"];
const EXTRA_KEYS = ["date_from", "date_to", "phishing_label", "resolution_outcome"];

export async function incidentListPage(root, ctx) {
  const staff = isStaff(ctx.me.role);
  const query = ctx.query;
  const users = staff ? await loadUsers().catch(() => []) : [];

  // applied filters from URL (without paging)
  const applied = {};
  for (const key of FILTER_KEYS) if (query[key]) applied[key] = query[key];

  // ----- Header -----
  const exportBtn = el("button", {
    type: "button",
    class: "btn",
    onclick: () => run(exportBtn, async () => {
      const name = await downloadCsv(applied);
      toast("Exported " + name, "ok");
    })
  }, icon("download", 15), "Export CSV");

  root.append(el("div", { class: "page-header" },
    el("div", null,
      el("h1", null, staff ? "Incidents" : "My incidents"),
      el("p", { class: "page-subtitle" }, staff
        ? "Triage incoming security reports, filter by severity or responder, and export audit CSVs."
        : "Track the status of security incidents you have reported.")),
    el("div", { class: "header-actions" },
      staff ? exportBtn : null,
      el("a", { class: "btn primary", href: "/incidents/new" }, icon("plus", 15), "Report incident"))));

  // ----- Quick Status Tabs (Jakob's Law: Jira / GitHub Issues pattern) -----
  const statusTabs = el("div", { class: "status-tabs", role: "tablist" });
  const tabDefs = [
    { label: "All", params: { ...applied, status: "", overdue: "" }, active: !applied.status && applied.overdue !== "true" },
    ...STATUSES.map((s) => ({
      label: s,
      params: { ...applied, status: s, overdue: "" },
      active: applied.status === s && applied.overdue !== "true"
    })),
    { label: "Overdue", params: { ...applied, status: "", overdue: "true" }, active: applied.overdue === "true", cls: "overdue-tab", iconName: "clock" }
  ];
  for (const t of tabDefs) {
    statusTabs.append(el("a", {
      href: "/incidents" + qs(t.params),
      class: "status-tab " + (t.cls || "") + (t.active ? " active" : ""),
      role: "tab",
      "aria-selected": t.active ? "true" : "false"
    }, t.iconName ? icon(t.iconName, 13) : null, t.label));
  }
  root.append(statusTabs);

  // ----- Compact Filter Card -----
  const responders = users.filter((u) => (u.role === "IT Staff" || u.role === "Administrator") && u.is_active !== false);
  const controls = {
    type: select(TYPES, { placeholder: "All types", value: query.type }),
    severity: select(SEVERITIES, { placeholder: "All severities", value: query.severity }),
    assigned_to: responders.length > 0
      ? select(responders.map((u) => ({ value: u.user_id, label: u.full_name })), { placeholder: "Any responder", value: query.assigned_to })
      : el("input", { type: "number", min: "1", placeholder: "User ID", value: query.assigned_to }),
    sort: select([{ value: "newest", label: "Newest first" }, { value: "severity_desc", label: "Most severe first" }], { placeholder: "Default", value: query.sort }),
    date_from: el("input", { type: "date", value: query.date_from }),
    date_to: el("input", { type: "date", value: query.date_to }),
    phishing_label: select(["Possible Phishing", "None"], { placeholder: "Any", value: query.phishing_label }),
    resolution_outcome: select(OUTCOMES, { placeholder: "Any outcome", value: query.resolution_outcome })
  };

  const hasExtraActive = EXTRA_KEYS.some((k) => Boolean(query[k]));
  const extraBox = el("div", { class: "more-filters", hidden: !hasExtraActive },
    el("div", { class: "filters-bar" },
      field("Date from", controls.date_from),
      field("Date to", controls.date_to),
      field("Phishing label", controls.phishing_label),
      field("Resolution outcome", controls.resolution_outcome)));

  const moreBtn = el("button", {
    type: "button",
    class: "btn ghost small",
    onclick: () => {
      extraBox.hidden = !extraBox.hidden;
      moreBtn.replaceChildren(icon("filter", 14), extraBox.hidden ? "More filters" : "Fewer filters");
    }
  }, icon("filter", 14), hasExtraActive ? "Fewer filters" : "More filters");

  const filterForm = el("form", {
    onsubmit: (e) => {
      e.preventDefault();
      const next = {};
      if (applied.status) next.status = applied.status;
      if (applied.overdue) next.overdue = applied.overdue;
      for (const [key, ctrl] of Object.entries(controls)) {
        if (!staff && key === "assigned_to") continue;
        if (ctrl.value) next[key] = ctrl.value;
      }
      ctx.go("/incidents" + qs(next));
    }
  },
    el("div", { class: "filters-bar" },
      field("Type", controls.type),
      field("Severity", controls.severity),
      staff ? field("Assigned to", controls.assigned_to) : null,
      field("Sort by", controls.sort),
      el("div", { class: "btn-row", style: "margin-top:0" },
        el("button", { class: "btn primary", type: "submit" }, "Apply"),
        moreBtn,
        Object.keys(applied).length > 0 ? el("a", { class: "btn ghost small", href: "/incidents" }, "Reset") : null)),
    extraBox);

  root.append(card(null, filterForm));

  // ----- Active Filter Chips -----
  const labels = {
    type: "Type", status: "Status", severity: "Severity", assigned_to: "Assignee",
    date_from: "From", date_to: "To", phishing_label: "Phishing", overdue: "Overdue",
    resolution_outcome: "Outcome", sort: "Sort"
  };
  const activeEntries = Object.entries(applied);
  if (activeEntries.length > 0) {
    const chips = el("div", { class: "active-chips" });
    for (const [k, v] of activeEntries) {
      const without = { ...applied };
      delete without[k];
      const shownVal = k === "assigned_to" ? nameOf(users, v) : (k === "sort" && v === "severity_desc" ? "Most severe" : v);
      chips.append(el("span", { class: "chip" },
        labels[k] + ": " + shownVal,
        el("a", { href: "/incidents" + qs(without), "aria-label": "Remove " + labels[k] + " filter", title: "Remove filter" }, icon("x", 12))));
    }
    root.append(chips);
  }

  // ----- Results Card -----
  const page = Number(query.page) > 0 ? Number(query.page) : 1;
  const holder = el("div", null, loadingState("Loading incidents..."));
  root.append(holder);

  let data;
  try {
    data = await api("GET", "/api/incidents" + qs({ ...applied, page: page, page_size: 20 }));
  } catch (err) {
    holder.replaceChildren();
    showError(holder, err);
    return;
  }

  holder.replaceChildren();
  const rows = list(data);
  const total = data.total !== undefined ? data.total : rows.length;

  if (rows.length === 0) {
    holder.append(card(null, emptyState({
      iconName: "inbox",
      title: "No matching incidents",
      text: activeEntries.length > 0
        ? "Try clearing or loosening one of your active filters to see more results."
        : "No security incidents have been reported yet.",
      actionHref: activeEntries.length > 0 ? "/incidents" : "/incidents/new",
      actionLabel: activeEntries.length > 0 ? "Clear filters" : "Report incident"
    })));
    return;
  }

  const body = rows.map((r) => el("tr", {
    class: "clickable",
    onclick: (e) => { if (!e.target.closest("a")) location.href = "/incidents/" + r.incident_id; }
  },
    el("td", null, el("a", { class: "id-link", href: "/incidents/" + r.incident_id }, "#" + r.incident_id)),
    el("td", { style: "white-space:nowrap" }, r.incident_date),
    el("td", { style: "font-weight:500" }, r.type),
    el("td", null, sevBadge(r.severity)),
    el("td", null,
      el("div", { class: "inline", style: "gap:.35rem" },
        statusBadge(r.status),
        r.is_overdue ? badge("Overdue", "b-overdue", "clock") : null)),
    staff ? el("td", null, userChip(nameOf(users, r.assigned_to))) : null,
    el("td", null, r.phishing_label && r.phishing_label !== "None" ? badge("Possible Phishing", "b-phish", "shield") : el("span", { class: "muted" }, "—")),
    el("td", null, r.resolution_outcome ? badge(r.resolution_outcome) : el("span", { class: "muted" }, "—"))));

  const tableCard = el("section", { class: "card card-flush" },
    el("div", { class: "table-wrap" }, el("table", null,
      el("thead", null, el("tr", null,
        el("th", null, "ID"),
        el("th", null, "Date"),
        el("th", null, "Type"),
        el("th", null, "Severity"),
        el("th", null, "Status"),
        staff ? el("th", null, "Assignee") : null,
        el("th", null, "Phishing"),
        el("th", null, "Outcome"))),
      el("tbody", null, body))),
    pager(page, data.page_size || 20, total, (p) => ctx.go("/incidents" + qs({ ...applied, page: p }))));

  holder.append(tableCard);
}
