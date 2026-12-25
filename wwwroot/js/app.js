import { api, session, qs, resetCaches, isStaff, ApiError } from "./api.js";
import { el, clear, showError } from "./ui.js";
import { loginPage } from "./pages/login.js";
import { dashboardPage } from "./pages/dashboard.js";
import { incidentListPage } from "./pages/incident-list.js";
import { incidentFormPage } from "./pages/incident-form.js";
import { incidentDetailPage } from "./pages/incident-detail.js";
import { notificationsPage } from "./pages/notifications.js";
import { phishingPage } from "./pages/phishing.js";
import { usersPage } from "./pages/users.js";
import { settingsPage } from "./pages/settings.js";

const STAFF = ["IT Staff", "Administrator"];

// <body data-page="..."> is set by each Razor view in Views/Pages
const pages = {
  login: { run: loginPage, isPublic: true },
  dashboard: { run: dashboardPage, roles: STAFF },
  incidents: { run: incidentListPage },
  "incident-new": { run: incidentFormPage },
  "incident-detail": { run: incidentDetailPage },
  notifications: { run: notificationsPage },
  phishing: { run: phishingPage },
  users: { run: usersPage, roles: ["Administrator"] },
  settings: { run: settingsPage, roles: STAFF }
};

const topbar = document.getElementById("topbar");
let unread = 0;
let bellTimer = null;

// plain page navigation (each page is its own MVC view)
function go(path) {
  location.assign(path);
}

function homePath(me) {
  if (!me) return "/login";
  return isStaff(me.role) ? "/dashboard" : "/incidents";
}

// ---------- top bar ----------

function navLinks(me) {
  const links = [];
  if (isStaff(me.role)) links.push(["/dashboard", "Dashboard"]);
  links.push(["/incidents", "Incidents"]);
  links.push(["/incidents/new", "Report incident"]);
  links.push(["/phishing", "Email checker"]);
  if (me.role === "Administrator") links.push(["/users", "Users"]);
  if (isStaff(me.role)) links.push(["/settings", "Response targets"]);
  return links;
}

function renderTopbar(me, path) {
  clear(topbar);
  topbar.append(el("a", { class: "brand", href: "/" }, "CyLog"));
  if (!me) return;

  const nav = el("nav", { class: "nav" });
  for (const [href, label] of navLinks(me)) {
    const active = path === href || (href === "/incidents" && /^\/incidents\/\d+$/.test(path));
    nav.append(el("a", { href: href, class: active ? "active" : "" }, label));
  }
  topbar.append(nav);

  const badge = el("span", { id: "bellBadge", class: "bell-badge" + (unread > 0 ? "" : " hidden") }, String(unread));
  topbar.append(el("div", { class: "userbox" },
    el("a", { class: "bell", href: "/notifications", title: "Notifications" }, "Notifications", badge),
    el("span", null, (me.full_name || "User #" + me.user_id) + " (" + me.role + ")"),
    el("button", { class: "btn small", onclick: logout }, "Log out")));
}

function updateBellBadge() {
  const node = document.getElementById("bellBadge");
  if (!node) return;
  node.textContent = String(unread);
  node.className = "bell-badge" + (unread > 0 ? "" : " hidden");
}

// FR-018: unread count for the bell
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
    // notifications not available: keep the old number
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

async function logout() {
  const me = session.get();
  if (me && me.mode === "cookie") {
    try {
      await api("POST", "/api/auth/logout", null, { noRedirect: true });
    } catch (e) {
      // the local session is cleared anyway
    }
  }
  session.clear();
  resetCaches();
  stopBell();
  go("/login");
}

// ---------- footer health check ----------

function checkHealth() {
  const node = document.getElementById("health");
  if (!node) return;
  node.textContent = "Health check unavailable";
  node.className = "health warn";
}

// ---------- page start ----------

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

  renderTopbar(me, path);

  if (page.roles && !page.roles.includes(me.role)) {
    root.append(el("div", { class: "alert error" }, "You do not have permission to view this page. "),
      el("a", { class: "btn", href: homePath(me) }, "Go to my home page"));
    return;
  }

  const query = Object.fromEntries(new URLSearchParams(location.search));
  const ctx = { me: me, params: [root.dataset.id], query: query, go: go, refreshBell: refreshBell };
  try {
    await page.run(root, ctx);
  } catch (err) {
    showError(root, err);
  }

  if (me) {
    refreshBell();
    startBell();
  }
}

window.addEventListener("cylog:unauth", () => {
  if (!session.get()) return;
  session.clear();
  resetCaches();
  stopBell();
  location.replace("/login");
});

// FR-001/002: with a cookie session, ask the server who we are (GET /api/auth/me)
async function restoreSession() {
  const me = session.get();
  if (!me || me.mode !== "cookie") return;
  try {
    const user = await api("GET", "/api/auth/me", null, { noRedirect: true });
    session.set({ mode: "cookie", user_id: user.user_id, role: user.role, full_name: user.full_name });
  } catch (err) {
    if (err instanceof ApiError && err.status === 401) {
      session.clear();
      resetCaches();
    }
  }
}

async function boot() {
  checkHealth();
  await restoreSession();
  await startPage();
}

boot();
