import { api, qs, list } from "../api.js";
import { el, badge, fmtDateTime, pager, showError, toast, run } from "../ui.js";

// FR-018: GET /api/notifications and PATCH /api/notifications/{id}/read
export async function notificationsPage(root, ctx) {
  const onlyUnread = ctx.query.unread === "true";
  const page = Number(ctx.query.page) > 0 ? Number(ctx.query.page) : 1;

  root.append(el("div", { class: "header-row" },
    el("h1", null, "Notifications"),
    el("span", { class: "spacer" }),
    el("a", { class: "btn small", href: onlyUnread ? "/notifications" : "/notifications?unread=true" }, onlyUnread ? "Show all" : "Show unread only")));

  const holder = el("div", null, el("p", { class: "loading" }, "Loading..."));
  root.append(holder);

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
    const allBtn = el("button", { class: "btn small", onclick: () => run(allBtn, async () => {
      for (const n of unreadRows) await api("PATCH", "/api/notifications/" + n.notification_id + "/read");
    }, "All marked as read.", async () => { await ctx.refreshBell(); ctx.go("/notifications" + qs({ unread: onlyUnread ? "true" : "", page: page })); }) }, "Mark all on this page as read");
    holder.append(el("div", { class: "btn-row" }, allBtn));
  }

  if (rows.length === 0) {
    holder.append(el("div", { class: "alert info" }, onlyUnread ? "You have no unread notifications." : "You have no notifications yet."));
    return;
  }

  async function open(n) {
    try {
      if (!n.is_read) await api("PATCH", "/api/notifications/" + n.notification_id + "/read");
      await ctx.refreshBell();
    } catch (err) {
      toast(err.message, "error");
    }
    location.href = "/incidents/" + n.incident_id;
  }

  holder.append(el("ul", { class: "timeline" }, rows.map((n) => el("li", null,
    el("div", { class: "meta" }, fmtDateTime(n.created_at), " ", n.is_read ? null : badge("New", "b-unread")),
    el("div", { class: "text" }, n.message),
    el("div", { class: "btn-row" },
      el("button", { class: "btn small", onclick: () => open(n) }, "Open incident #" + n.incident_id),
      n.is_read ? null : el("button", { class: "btn small", onclick: (e) => run(e.target, () => api("PATCH", "/api/notifications/" + n.notification_id + "/read"), "Marked as read.", async () => {
        await ctx.refreshBell();
        ctx.go("/notifications" + qs({ unread: onlyUnread ? "true" : "", page: page }));
      }) }, "Mark as read"))))));

  holder.append(pager(page, data.page_size || 20, total, (p) => ctx.go("/notifications" + qs({ unread: onlyUnread ? "true" : "", page: p }))));
}
