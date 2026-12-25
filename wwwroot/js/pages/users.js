import { api, qs, list, resetCaches } from "../api.js";
import { el, select, icon, avatar, badge, alertBox, loadingState, emptyState, confirmModal, showError, run, ROLES } from "../ui.js";

// FR-002 / FR-004: Administrator user & role management
export async function usersPage(root, ctx) {
  const role = ctx.query.role || "";
  const banner = el("div");

  root.append(el("div", { class: "page-header" },
    el("div", null,
      el("h1", null, "Users & roles"),
      el("p", { class: "page-subtitle" }, "Assign Reporter, IT Staff, or Administrator roles and manage account access."))));

  // Role filter tabs
  const roleTabs = el("div", { class: "status-tabs", role: "tablist" },
    [{ label: "All users", val: "" }, ...ROLES.map((r) => ({ label: r, val: r }))].map((t) =>
      el("a", {
        href: "/users" + qs({ role: t.val }),
        class: "status-tab" + (role === t.val ? " active" : ""),
        role: "tab",
        "aria-selected": role === t.val ? "true" : "false"
      }, t.label)));

  root.append(roleTabs, banner);

  const holder = el("div", null, loadingState("Loading users..."));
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

  if (rows.length === 0) {
    holder.append(el("section", { class: "card" }, emptyState({
      iconName: "users",
      title: "No users match this role",
      text: "Try selecting \"All users\" to see every account in CyLog."
    })));
    return;
  }

  const body = rows.map((u) => {
    let origActive = u.is_active !== false;
    const roleSelect = select(ROLES, { value: u.role, ariaLabel: "Role for " + u.full_name });
    const statusPill = badge(origActive ? "Active" : "Inactive", origActive ? "b-active" : "b-inactive");

    const activeInput = el("input", {
      type: "checkbox",
      checked: origActive,
      onchange: () => {
        statusPill.textContent = activeInput.checked ? "Active" : "Inactive";
        statusPill.className = "badge " + (activeInput.checked ? "b-active" : "b-inactive");
      }
    });
    const toggle = el("label", { class: "switch" },
      activeInput,
      el("span", { class: "switch-track" }),
      statusPill);

    const saveBtn = el("button", {
      type: "button",
      class: "btn small primary",
      onclick: async () => {
        if (origActive && !activeInput.checked) {
          const ok = await confirmModal({
            title: "Deactivate " + u.full_name + "?",
            message: "Deactivated users are signed out immediately and cannot log in. Any open incidents assigned to them will need reassignment.",
            confirmText: "Deactivate user",
            confirmKind: "danger"
          });
          if (!ok) {
            activeInput.checked = true;
            statusPill.textContent = "Active";
            statusPill.className = "badge b-active";
            return;
          }
        }
        await run(saveBtn, async () => {
          const updated = await api("PATCH", "/api/users/" + u.user_id, {
            role: roleSelect.value,
            is_active: activeInput.checked
          });
          origActive = updated.is_active !== false;
          resetCaches();
          if (Array.isArray(updated.unassigned_responder_incident_ids) && updated.unassigned_responder_incident_ids.length > 0) {
            const links = updated.unassigned_responder_incident_ids.map((incId, idx) => [
              idx > 0 ? ", " : "",
              el("a", { class: "id-link", href: "/incidents/" + incId }, "#" + incId)
            ]);
            banner.replaceChildren(alertBox("warn",
              el("strong", null, updated.full_name + " still has active incidents: "),
              links,
              ". Open each incident to assign a new responder."));
          }
        }, "Updated " + u.full_name + ".");
      }
    }, icon("check", 14), "Save");

    return el("tr", null,
      el("td", null,
        el("div", { class: "user-chip" },
          avatar(u.full_name),
          el("div", { style: "min-width:0" },
            el("div", { style: "font-weight:600" }, u.full_name),
            el("div", { class: "muted small-text" }, u.email)))),
      el("td", { style: "min-width:165px" }, roleSelect),
      el("td", null, toggle),
      el("td", { style: "text-align:right" }, saveBtn));
  });

  holder.append(el("section", { class: "card card-flush" },
    el("div", { class: "table-wrap" }, el("table", null,
      el("thead", null, el("tr", null,
        el("th", null, "User"),
        el("th", null, "Role"),
        el("th", null, "Account status"),
        el("th", { style: "text-align:right" }, "Action"))),
      el("tbody", null, body))),
    el("div", { class: "pager" },
      el("span", null, rows.length + " user" + (rows.length === 1 ? "" : "s") + " shown"),
      el("span", { class: "muted small-text" }, "At least one active Administrator must always remain."))));
}
