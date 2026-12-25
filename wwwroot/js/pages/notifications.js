import { api, qs, list } from "../api.js";
import { el, icon, badge, timeTag, pager, loadingState, emptyState, showError, toast, run } from "../ui.js";

// FR-018: Notifications inbox
export async function notificationsPage(root, ctx) {
  let onlyUnread = ctx.query.unread === "true";
  let page = Number(ctx.query.page) > 0 ? Number(ctx.query.page) : 1;

  const holder = el("div");
  const headerActions = el("div", { class: "header-actions" });

  const tabAll = el("a", {
    href: "/notifications",
    class: "tab-btn" + (!onlyUnread ? " active" : "")
  }, "All");
  const tabUnread = el("a", {
    href: "/notifications?unread=true",
    class: "tab-btn" + (onlyUnread ? " active" : "")
  }, "Unread only");

  root.append(
    el("div", { class: "page-header" },
      el("div", null,
        el("h1", null, "Notifications"),
        el("p", { class: "page-subtitle" }, "Updates when incidents are assigned, returned, waiting for review, or overdue.")),
      headerActions),
    el("div", { style: "margin-bottom:1rem" }, el("div", { class: "tabs" }, tabAll, tabUnread)),
    holder);

  async function load() {
    holder.replaceChildren(loadingState("Loading notifications..."));
    headerActions.replaceChildren();

    let data;
    try {
      data = await api("GET", "/api/notifications" + qs({ unread: onlyUnread ? "true" : "", page: page, page_size: 20 }));
    } catch (err) {
      holder.replaceChildren();
      showError(holder, err);
      return;
    }

    holder.replaceChildren();
    const rows = list(data);
    const total = data.total !== undefined ? data.total : rows.length;
    const unreadRows = rows.filter((n) => !n.is_read);

    if (unreadRows.length > 0) {
      const allBtn = el("button", {
        type: "button",
        class: "btn small",
        onclick: () => run(allBtn, async () => {
          await Promise.all(unreadRows.map((n) => api("PATCH", "/api/notifications/" + n.notification_id + "/read")));
        }, "Marked all as read.", async () => {
          await ctx.refreshBell();
          await load();
        })
      }, icon("check", 14), "Mark page as read");
      headerActions.append(allBtn);
    }

    if (rows.length === 0) {
      holder.append(el("section", { class: "card" }, emptyState({
        iconName: "bell",
        title: onlyUnread ? "All caught up" : "No notifications yet",
        text: onlyUnread
          ? "You have no unread notifications right now."
          : "You'll be notified here when incidents are assigned, resolved, returned, or overdue."
      })));
      return;
    }

    async function openIncident(n) {
      try {
        if (!n.is_read) await api("PATCH", "/api/notifications/" + n.notification_id + "/read");
        await ctx.refreshBell();
      } catch (err) {
        toast(err.message, "error");
      }
      location.href = "/incidents/" + n.incident_id;
    }

    const listEl = el("div", null, rows.map((n) => {
      const msgLower = String(n.message || "").toLowerCase();
      const iconName = msgLower.includes("overdue")
        ? "alertTriangle"
        : (msgLower.includes("resolved") || msgLower.includes("closure") ? "checkCircle" : "bell");

      const markBtn = n.is_read ? null : el("button", {
        type: "button",
        class: "btn ghost small",
        onclick: () => run(markBtn,
          () => api("PATCH", "/api/notifications/" + n.notification_id + "/read"),
          "Marked as read.",
          async () => { await ctx.refreshBell(); await load(); })
      }, "Mark read");

      return el("div", { class: "notif-row" + (n.is_read ? "" : " unread") },
        el("span", { class: "notif-icon" }, icon(iconName, 17)),
        el("div", { style: "flex:1;min-width:0" },
          el("div", { style: "display:flex;align-items:center;gap:.45rem;flex-wrap:wrap;margin-bottom:.25rem" },
            n.is_read ? null : badge("New", "b-unread"),
            el("span", { class: "muted small-text" }, timeTag(n.created_at))),
          el("div", { style: "font-size:.89rem;font-weight:" + (n.is_read ? "400" : "500") }, n.message),
          el("div", { class: "btn-row", style: "margin-top:.55rem" },
            el("button", { type: "button", class: "btn small", onclick: () => openIncident(n) }, "Open incident #" + n.incident_id),
            markBtn)));
    }));

    holder.append(el("section", { class: "card card-flush" },
      listEl,
      pager(page, data.page_size || 20, total, (p) => {
        page = p;
        ctx.go("/notifications" + qs({ unread: onlyUnread ? "true" : "", page: p }));
      })));
  }

  await load();
}
