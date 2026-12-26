import { api, session, qs, list, resetCaches, isStaff } from "./api.js";
import { el, clear, icon, brandLogo, avatar, alertBox, fmtRelative, showError, toast } from "./ui.js";
import { loginPage } from "./pages/login.js";
import { dashboardPage } from "./pages/dashboard.js";
import { incidentListPage } from "./pages/incident-list.js";
import { incidentFormPage, clearReportDraft, retainOwnerDraft } from "./pages/incident-form.js";
import { incidentDetailPage } from "./pages/incident-detail.js";
import { notificationsPage } from "./pages/notifications.js";
import { phishingPage } from "./pages/phishing.js";
import { usersPage } from "./pages/users.js";
import { settingsPage } from "./pages/settings.js";

const STAFF = ["IT Staff", "Administrator"];

const pages = {
  login: { run: loginPage, isPublic: true, title: "Sign in" },
  dashboard: { run: dashboardPage, roles: STAFF, title: "Dashboard" },
  incidents: { run: incidentListPage, title: "Incidents" },
  "incident-new": { run: incidentFormPage, title: "Report incident", parent: ["/incidents", "Incidents"] },
  "incident-detail": { run: incidentDetailPage, title: "Incident", parent: ["/incidents", "Incidents"] },
  notifications: { run: notificationsPage, title: "Notifications" },
  phishing: { run: phishingPage, title: "Email checker" },
  users: { run: usersPage, roles: ["Administrator"], title: "Users" },
  settings: { run: settingsPage, roles: STAFF, title: "Response targets" }
};

const sidebar = document.getElementById("sidebar");
const backdrop = document.getElementById("sidebar-backdrop");
const topbar = document.getElementById("topbar");

let unread = 0;
let bellTimer = null;
let openPopover = null;

function go(path) {
  location.assign(path);
}

function homePath(me) {
  if (!me) return "/login";
  return isStaff(me.role) ? "/dashboard" : "/incidents";
}

function closeDrawer() {
  if (sidebar) sidebar.classList.remove("open");
  if (backdrop) backdrop.hidden = true;
}

function toggleDrawer() {
  if (!sidebar || !backdrop) return;
  const open = sidebar.classList.toggle("open");
  backdrop.hidden = !open;
}

if (backdrop) backdrop.addEventListener("click", closeDrawer);

function closePopovers() {
  if (openPopover) {
    openPopover.hidden = true;
    openPopover = null;
  }
}

document.addEventListener("click", (e) => {
  if (openPopover && !e.target.closest(".popover-wrap")) {
    closePopovers();
  }
});

document.addEventListener("keydown", (e) => {
  if (e.key === "Escape") {
    closePopovers();
    closeDrawer();
  }
});

// ==================== SIDEBAR ====================

function renderSidebar(me, path) {
  if (!sidebar) return;
  clear(sidebar);
  if (!me) return;

  const brand = el("a", { class: "sidebar-brand", href: homePath(me) },
    brandLogo(36),
    el("span", null,
      el("span", { class: "brand-title" }, "CyLog"),
      el("span", { class: "brand-sub" }, "Incident Logbook")));

  const cta = el("div", { class: "sidebar-cta" },
    el("a", { class: "btn primary", href: "/incidents/new" }, icon("plus", 16), "Report incident"));

  const workspaceLinks = [];
  if (isStaff(me.role)) workspaceLinks.push(["/dashboard", "Dashboard", "dashboard"]);
  workspaceLinks.push(["/incidents", isStaff(me.role) ? "Incidents" : "My incidents", "list"]);
  workspaceLinks.push(["/phishing", "Email checker", "mail"]);
  workspaceLinks.push(["/notifications", "Notifications", "bell", "sidebarBellBadge"]);

  const adminLinks = [];
  if (me.role === "Administrator") adminLinks.push(["/users", "Users & roles", "users"]);
  if (isStaff(me.role)) adminLinks.push(["/settings", "Response targets", "clock"]);

  function buildNavSection(label, items) {
    const navList = el("div", { class: "nav-list" });
    for (const [href, text, iconName, badgeId] of items) {
      const active = path === href || (href === "/incidents" && /^\/incidents\/\d+$/.test(path));
      const badgeEl = badgeId
        ? el("span", { id: badgeId, class: "nav-item-badge" + (unread > 0 ? "" : " hidden") }, String(unread))
        : null;
      navList.append(el("a", {
        href: href,
        class: "nav-item" + (active ? " active" : ""),
        "aria-current": active ? "page" : null,
        onclick: closeDrawer
      }, icon(iconName, 17), el("span", null, text), badgeEl));
    }
    return el("div", null, el("div", { class: "nav-section-label" }, label), navList);
  }

  const nav = el("nav", { class: "sidebar-nav" },
    buildNavSection("Workspace", workspaceLinks),
    adminLinks.length > 0 ? buildNavSection("Administration", adminLinks) : null);

  const displayName = me.full_name || "User #" + me.user_id;
  const foot = el("div", { class: "sidebar-footer" },
    el("div", { class: "sidebar-user" },
      avatar(displayName),
      el("div", { class: "sidebar-user-info" },
        el("div", { class: "sidebar-user-name" }, displayName),
        el("div", { class: "sidebar-user-role" }, me.role)),
      el("button", {
        type: "button",
        class: "icon-btn",
        style: "color:#94a3b8",
        title: "Sign out",
        "aria-label": "Sign out",
        onclick: logout
      }, icon("logout", 16))));

  sidebar.append(brand, cta, nav, foot);
}

// ==================== TOPBAR ====================

function renderTopbar(me, pageName, pageMeta, rootId) {
  if (!topbar) return;
  clear(topbar);
  if (!me) return;

  const menuBtn = el("button", {
    type: "button",
    class: "menu-toggle",
    "aria-label": "Open menu",
    onclick: toggleDrawer
  }, icon("menu", 18));

  const crumb = el("nav", { class: "breadcrumb", "aria-label": "Breadcrumb" });
  if (pageMeta.parent) {
    crumb.append(
      el("a", { href: pageMeta.parent[0] }, pageMeta.parent[1]),
      icon("chevronRight", 14));
  }
  const currentTitle = pageName === "incident-detail" && rootId
    ? "Incident #" + rootId
    : (pageName === "incidents" && !isStaff(me.role) ? "My incidents" : pageMeta.title);
  crumb.append(el("span", { class: "crumb-current" }, currentTitle));

  // Notification Bell + Live Dropdown Popover
  const bellPopover = el("div", { class: "popover", hidden: true });
  const bellDot = el("span", { id: "bellBadge", class: "bell-dot" + (unread > 0 ? "" : " hidden") }, unread > 99 ? "99+" : String(unread));
  const bellBtn = el("button", {
    type: "button",
    class: "icon-btn",
    title: "Notifications",
    "aria-label": "Notifications",
    onclick: async (e) => {
      e.stopPropagation();
      const willOpen = bellPopover.hidden;
      closePopovers();
      if (willOpen) {
        bellPopover.hidden = false;
        openPopover = bellPopover;
        await loadBellPopover(bellPopover);
      }
    }
  }, icon("bell", 18), bellDot);

  // User Avatar Menu Popover
  const displayName = me.full_name || "User #" + me.user_id;
  const userPopover = el("div", { class: "popover menu-popover", hidden: true },
    el("div", { class: "menu-section menu-profile" },
      el("div", { style: "font-weight:600;font-size:.88rem" }, displayName),
      el("div", { class: "muted small-text" }, me.role)),
    el("div", { class: "menu-section" },
      el("a", { class: "menu-btn", href: "/incidents/new" }, icon("plus", 15), "Report incident"),
      el("a", { class: "menu-btn", href: "/notifications" }, icon("bell", 15), "All notifications"),
      isStaff(me.role) ? el("a", { class: "menu-btn", href: "/settings" }, icon("clock", 15), "Response targets") : null),
    el("div", { class: "menu-section" },
      el("button", { type: "button", class: "menu-btn danger-text", onclick: logout }, icon("logout", 15), "Sign out")));

  const userTrigger = el("button", {
    type: "button",
    class: "user-trigger",
    "aria-label": "Account menu",
    onclick: (e) => {
      e.stopPropagation();
      const willOpen = userPopover.hidden;
      closePopovers();
      if (willOpen) {
        userPopover.hidden = false;
        openPopover = userPopover;
      }
    }
  }, avatar(displayName, "sm"), el("span", { class: "user-trigger-name" }, displayName), icon("chevronDown", 14));

  const quickReport = pageName !== "incident-new"
    ? el("a", { class: "btn primary small topbar-report-btn", href: "/incidents/new" }, icon("plus", 14), el("span", null, "Report"))
    : null;

  topbar.append(
    el("div", { class: "topbar-left" }, menuBtn, crumb),
    el("div", { class: "topbar-right" },
      quickReport,
      el("div", { class: "popover-wrap" }, bellBtn, bellPopover),
      el("div", { class: "popover-wrap" }, userTrigger, userPopover)));
}

async function loadBellPopover(box) {
  box.replaceChildren(
    el("div", { class: "popover-header" }, el("span", null, "Notifications")),
    el("div", { class: "popover-body", style: "padding:1rem" }, el("span", { class: "muted small-text" }, "Loading...")));

  try {
    const data = await api("GET", "/api/notifications" + qs({ page: 1, page_size: 6 }), null, { noRedirect: true });
    const rows = list(data);
    if (data && data.unread_count !== undefined) {
      unread = Number(data.unread_count) || 0;
      updateBellBadge();
    }

    const body = el("div", { class: "popover-body" });
    if (rows.length === 0) {
      body.append(el("div", { style: "padding:1.5rem 1rem;text-align:center", class: "muted small-text" }, "You're all caught up."));
    } else {
      for (const n of rows) {
        body.append(el("button", {
          type: "button",
          class: "popover-item" + (n.is_read ? "" : " unread"),
          onclick: async () => {
            if (!n.is_read) {
              try { await api("PATCH", "/api/notifications/" + n.notification_id + "/read", null, { noRedirect: true }); } catch (e) {}
            }
            location.href = "/incidents/" + n.incident_id;
          }
        },
          el("span", { class: "popover-item-dot" + (n.is_read ? " read" : "") }),
          el("div", { style: "min-width:0;flex:1" },
            el("div", { style: "font-size:.83rem;line-height:1.35;margin-bottom:.2rem" }, n.message),
            el("div", { class: "muted", style: "font-size:.74rem" }, "Incident #" + n.incident_id + " · " + fmtRelative(n.created_at)))));
      }
    }

    box.replaceChildren(
      el("div", { class: "popover-header" },
        el("span", null, "Notifications"),
        unread > 0 ? el("span", { class: "badge b-unread" }, unread + " new") : null),
      body,
      el("div", { class: "popover-footer" }, el("a", { href: "/notifications" }, "View all notifications")));
  } catch (err) {
    box.replaceChildren(
      el("div", { class: "popover-header" }, el("span", null, "Notifications")),
      el("div", { style: "padding:1rem" }, el("span", { class: "muted small-text" }, "Unable to load notifications.")));
  }
}

function updateBellBadge() {
  const topNode = document.getElementById("bellBadge");
  if (topNode) {
    topNode.textContent = unread > 99 ? "99+" : String(unread);
    topNode.className = "bell-dot" + (unread > 0 ? "" : " hidden");
  }
  const sideNode = document.getElementById("sidebarBellBadge");
  if (sideNode) {
    sideNode.textContent = unread > 99 ? "99+" : String(unread);
    sideNode.className = "nav-item-badge" + (unread > 0 ? "" : " hidden");
  }
}

async function refreshBell() {
  const me = session.get();
  if (!me) {
    unread = 0;
    updateBellBadge();
    return;
  }
  try {
    const data = await api("GET", "/api/notifications" + qs({ unread: "true", page_size: 1 }), null, { noRedirect: true });
    unread = Number((data && (data.unread_count !== undefined ? data.unread_count : data.total)) || 0);
  } catch (e) {
    // keep previous badge count
  }
  updateBellBadge();
}

function startBell() {
  if (bellTimer) return;
  bellTimer = setInterval(refreshBell, 30000);
}

function stopBell() {
  if (bellTimer) clearInterval(bellTimer);
  bellTimer = null;
  unread = 0;
}

// Other tabs share the cookie, but each tab owns its own draft.
const logoutChannel = typeof BroadcastChannel === "function" ? new BroadcastChannel("cylog-logout") : null;
logoutChannel?.addEventListener("message", () => {
  clearReportDraft();
  location.replace("/login");
});
window.addEventListener("pageshow", event => {
  if (event.persisted) location.reload();
});
window.addEventListener("storage", event => {
  if (event.key !== "cylog_session") return;
  const previous = JSON.parse(event.oldValue || "null");
  const next = session.get();
  if (previous?.user_id !== next?.user_id) location.reload();
});

async function logout() {
  clearReportDraft();
  const me = session.get();
  if (me && me.mode === "cookie") {
    try {
      await api("POST", "/api/auth/logout", null, { noRedirect: true });
    } catch (e) {
      // local session clears either way
    }
  }
  logoutChannel?.postMessage("logout");
  session.clear();
  resetCaches();
  stopBell();
  go("/login");
}

// ==================== PAGE BOOT ====================

async function startPage() {
  const name = document.body.dataset.page;
  const path = location.pathname;
  const me = session.get();

  if (name === "home") {
    location.replace(homePath(me));
    return;
  }

  const page = pages[name];
  const root = document.getElementById("page");
  if (!page || !root) return;

  if (!page.isPublic && !me) {
    location.replace("/login");
    return;
  }

  if (page.isPublic && me && name === "login") {
    location.replace(homePath(me));
    return;
  }

  if (!page.isPublic) {
    renderSidebar(me, path);
    renderTopbar(me, name, page, root.dataset.id);
  }

  if (page.roles && !page.roles.includes(me.role)) {
    root.append(
      alertBox("error",
        el("div", { style: "font-weight:600;margin-bottom:.35rem" }, "Access denied"),
        el("p", null, "You do not have permission to view this page."),
        el("div", { class: "btn-row" }, el("a", { class: "btn primary small", href: homePath(me) }, "Go to my workspace"))));
    return;
  }

  const query = Object.fromEntries(new URLSearchParams(location.search));
  const ctx = { me: me, params: [root.dataset.id], query: query, go: go, refreshBell: refreshBell };
  try {
    await page.run(root, ctx);
  } catch (err) {
    showError(root, err);
  }

  if (me && !page.isPublic) {
    refreshBell();
    startBell();
  }
}

window.addEventListener("cylog:unauth", () => {
  if (!session.get()) return;
  session.clear();
  resetCaches();
  stopBell();
  toast("Your session expired. Please sign in again.", "error");
  location.replace("/login");
});

async function restoreSession() {
  // Verify the cookie on every boot, including when local storage is empty.
  try {
    const user = await api("GET", "/api/auth/me", null, { noRedirect: true });
    retainOwnerDraft(user.user_id);
    session.set({ mode: "cookie", user_id: user.user_id, role: user.role, full_name: user.full_name });
  } catch (err) {
    // Never restore a draft using an unverified cached identity.
    session.clear();
    resetCaches();
  }
}

async function boot() {
  await restoreSession();
  await startPage();
}

boot();
