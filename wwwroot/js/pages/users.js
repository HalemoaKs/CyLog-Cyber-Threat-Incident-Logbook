import { api, qs, list, resetCaches } from "../api.js";
import { el, select, showError, run, ROLES } from "../ui.js";

// FR-002 / FR-004: GET /api/users and PATCH /api/users/{id} (Administrator only)
export async function usersPage(root, ctx) {
  const role = ctx.query.role || "";

  const filter = select(ROLES, { placeholder: "All roles", value: role });
  filter.addEventListener("change", () => ctx.go("/users" + qs({ role: filter.value })));
  root.append(el("div", { class: "header-row" }, el("h1", null, "Users"), el("span", { class: "spacer" }), filter));

  const holder = el("div", null, el("p", { class: "loading" }, "Loading..."));
  root.append(holder);

  let data;
  try {
    data = await api("GET", "/api/users" + qs({ role: role }));
  } catch (err) {
    holder.replaceChildren();
    showError(holder, err);
    return;
  }
  holder.replaceChildren();
  const rows = list(data);

  const body = rows.map((u) => {
    const roleSelect = select(ROLES, { value: u.role });
    const active = el("input", { type: "checkbox", checked: u.is_active !== false });
    const btn = el("button", { class: "btn small primary", onclick: () => run(btn,
      () => api("PATCH", "/api/users/" + u.user_id, { role: roleSelect.value, is_active: active.checked }),
      "User updated.", () => { resetCaches(); }) }, "Save");
    return el("tr", null,
      el("td", null, String(u.user_id)),
      el("td", null, u.full_name),
      el("td", null, u.email),
      el("td", null, roleSelect),
      el("td", null, el("label", null, active, " Active")),
      el("td", null, btn));
  });

  holder.append(el("div", { class: "table-wrap" }, el("table", null,
    el("thead", null, el("tr", null, el("th", null, "ID"), el("th", null, "Name"), el("th", null, "Email"), el("th", null, "Role"), el("th", null, "Status"), el("th", null, ""))),
    el("tbody", null, body))));
  holder.append(el("p", { class: "muted small-text" }, rows.length + " user" + (rows.length === 1 ? "" : "s") + " shown."));
  holder.append(el("p", { class: "muted small-text" }, "A deactivated responder leaves incidents without an owner, so reassign them from the incident page."));
}
