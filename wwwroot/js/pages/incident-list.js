import { api, qs, list, loadUsers, nameOf, downloadCsv, isStaff } from "../api.js";
import { el, field, select, card, badge, sevBadge, statusBadge, pager, showError, toast, run, TYPES, SEVERITIES, STATUSES, OUTCOMES } from "../ui.js";

const FILTER_KEYS = ["type", "status", "severity", "assigned_to", "date_from", "date_to", "phishing_label", "overdue", "resolution_outcome", "sort"];

export async function incidentListPage(root, ctx) {
  const staff = isStaff(ctx.me.role);
  const query = ctx.query;
  const users = staff ? await loadUsers() : [];

  const header = el("div", { class: "header-row" },
    el("h1", null, staff ? "Incidents" : "My incidents"),
    el("span", { class: "spacer" }),
    el("a", { class: "btn primary", href: "/incidents/new" }, "Report incident"));
  root.append(header);

  // ----- filter bar (FR-008) -----
  const responders = users.filter((u) => (u.role === "IT Staff" || u.role === "Administrator") && u.is_active !== false);
  const controls = {
    type: select(TYPES, { placeholder: "Any", value: query.type }),
    status: select(STATUSES, { placeholder: "Any", value: query.status }),
    severity: select(SEVERITIES, { placeholder: "Any", value: query.severity }),
    assigned_to: responders.length > 0
      ? select(responders.map((u) => ({ value: u.user_id, label: u.full_name })), { placeholder: "Anyone", value: query.assigned_to })
      : el("input", { type: "number", min: "1", placeholder: "User ID", value: query.assigned_to }),
    date_from: el("input", { type: "date", value: query.date_from }),
    date_to: el("input", { type: "date", value: query.date_to }),
    phishing_label: select(["Possible Phishing", "None"], { placeholder: "Any", value: query.phishing_label }),
    overdue: select([{ value: "true", label: "Overdue only" }, { value: "false", label: "Not overdue" }], { placeholder: "Any", value: query.overdue }),
    resolution_outcome: select(OUTCOMES, { placeholder: "Any", value: query.resolution_outcome }),
    sort: select([{ value: "newest", label: "Newest first" }, { value: "severity_desc", label: "Most severe first" }], { placeholder: "Default", value: query.sort })
  };
  const labels = {
    type: "Type", status: "Status", severity: "Severity", assigned_to: "Assigned to", date_from: "Date from", date_to: "Date to",
    phishing_label: "Phishing label", overdue: "Overdue", resolution_outcome: "Outcome", sort: "Sort"
  };

  const filterForm = el("form", { class: "filters", onsubmit: (e) => {
    e.preventDefault();
    ctx.go("/incidents" + qs(currentFilters()));
  } });
  const visible = staff ? FILTER_KEYS : FILTER_KEYS.filter((k) => k !== "assigned_to");
  for (const key of visible) filterForm.append(field(labels[key], controls[key]));
  filterForm.append(el("div", { class: "btn-row" },
    el("button", { class: "btn primary", type: "submit" }, "Apply"),
    el("a", { class: "btn", href: "/incidents" }, "Clear")));
  root.append(card(null, filterForm));

  function currentFilters() {
    const out = {};
    for (const key of visible) {
      const value = controls[key].value;
      if (value) out[key] = value;
    }
    return out;
  }

  // filters that were applied (from the address), without paging
  const applied = {};
  for (const key of FILTER_KEYS) if (query[key]) applied[key] = query[key];

  // ----- results -----
  const page = Number(query.page) > 0 ? Number(query.page) : 1;
  const holder = el("div", null, el("p", { class: "loading" }, "Loading..."));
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

  const exportBtn = el("button", { class: "btn", onclick: () => run(exportBtn, async () => {
    // FR-009: same filters as the list
    const name = await downloadCsv(applied);
    toast("Downloaded " + name, "ok");
  }) }, "Export CSV");
  const summaryRow = el("div", { class: "header-row" },
    el("span", { class: "muted" }, total + " incident" + (total === 1 ? "" : "s") + " found"),
    el("span", { class: "spacer" }),
    staff ? exportBtn : null);
  holder.append(summaryRow);

  if (rows.length === 0) {
    holder.append(el("div", { class: "alert info" }, "No incidents match your filters."));
    return;
  }

  const body = rows.map((r) => el("tr", { class: "clickable", onclick: () => { location.href = "/incidents/" + r.incident_id; } },
    el("td", null, "#" + r.incident_id),
    el("td", null, r.incident_date),
    el("td", null, r.type),
    el("td", null, sevBadge(r.severity)),
    el("td", null, statusBadge(r.status), " ", r.is_overdue ? badge("Overdue", "b-overdue") : null),
    el("td", null, nameOf(users, r.assigned_to)),
    el("td", null, r.phishing_label && r.phishing_label !== "None" ? badge(r.phishing_label, "b-phish") : ""),
    el("td", null, r.resolution_outcome || "")));

  holder.append(el("div", { class: "table-wrap" }, el("table", null,
    el("thead", null, el("tr", null,
      el("th", null, "ID"), el("th", null, "Date"), el("th", null, "Type"), el("th", null, "Severity"),
      el("th", null, "Status"), el("th", null, "Assigned to"), el("th", null, "Phishing"), el("th", null, "Outcome"))),
    el("tbody", null, body))));

  holder.append(pager(page, data.page_size || 20, total, (p) => ctx.go("/incidents" + qs({ ...applied, page: p }))));
}
