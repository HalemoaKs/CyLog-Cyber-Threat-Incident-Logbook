import { api, session, resetCaches } from "../api.js";
import { el, field, select, card, toast, ROLES } from "../ui.js";

export async function loginPage(root, ctx) {
  root.append(el("h1", null, "Cybersecurity Incident Logbook"));
  root.append(el("p", { class: "muted" }, "Report, assign, track and close security incidents in one place."));

  const message = el("div");
  const grid = el("div", { class: "grid grid-2" });
  root.append(message, grid);

  function showMessage(text, kind) {
    message.replaceChildren(el("div", { class: "alert " + kind }, text));
  }

  async function doLogin(email, password) {
    // FR-001: POST /api/auth/login starts a session cookie
    const user = await api("POST", "/api/auth/login", { email: email, password: password }, { noRedirect: true });
    session.set({ mode: "cookie", user_id: user.user_id, role: user.role, full_name: user.full_name });
    resetCaches();
    ctx.go("/");
  }

  // ----- sign in / register -----
  const email = el("input", { type: "email", autocomplete: "username", required: true });
  const password = el("input", { type: "password", autocomplete: "current-password", required: true });
  const signInBtn = el("button", { class: "btn primary", type: "submit" }, "Log in");
  const signIn = el("form", { onsubmit: async (e) => {
    e.preventDefault();
    signInBtn.disabled = true;
    try {
      await doLogin(email.value.trim(), password.value);
    } catch (err) {
      showMessage(err.message, "error");
    } finally {
      signInBtn.disabled = false;
    }
  } },
    field("Email", email),
    field("Password", password),
    el("div", { class: "btn-row" }, signInBtn));

  const regName = el("input", { type: "text", required: true });
  const regEmail = el("input", { type: "email", required: true });
  const regPassword = el("input", { type: "password", autocomplete: "new-password", required: true });
  const regBtn = el("button", { class: "btn", type: "submit" }, "Create account");
  const register = el("form", { onsubmit: async (e) => {
    e.preventDefault();
    regBtn.disabled = true;
    try {
      // FR-001: POST /api/auth/register creates a Reporter account
      await api("POST", "/api/auth/register", { full_name: regName.value.trim(), email: regEmail.value.trim(), password: regPassword.value }, { noRedirect: true });
      toast("Account created.", "ok");
      await doLogin(regEmail.value.trim(), regPassword.value);
    } catch (err) {
      showMessage(err.message, "error");
    } finally {
      regBtn.disabled = false;
    }
  } },
    field("Full name", regName),
    field("Email", regEmail),
    field("Password", regPassword),
    el("div", { class: "btn-row" }, regBtn));

  grid.append(
    card("Log in", signIn),
    card("New here? Create a Reporter account", register));

  // ----- temporary login (X-User-Id / X-User-Role headers) -----
  const tempId = el("input", { type: "number", min: "1", required: true });
  const tempRole = select(ROLES, { value: "IT Staff" });
  const tempName = el("input", { type: "text", placeholder: "Optional display name" });
  const tempForm = el("form", { onsubmit: (e) => {
    e.preventDefault();
    const id = Number(tempId.value);
    if (!id || id < 1) {
      showMessage("Enter a valid user ID.", "error");
      return;
    }
    session.set({ mode: "header", user_id: id, role: tempRole.value, full_name: tempName.value.trim() || "User #" + id });
    resetCaches();
    ctx.go("/");
  } },
    el("p", { class: "muted small-text" },
      "For testing until the login feature is finished. The app sends your user ID and role in the X-User-Id and X-User-Role headers."),
    field("User ID", tempId, "Use an ID from the users table."),
    field("Role", tempRole),
    field("Display name", tempName),
    el("div", { class: "btn-row" }, el("button", { class: "btn", type: "submit" }, "Use temporary login")));

  root.append(card("Temporary login (testing)", tempForm));
}
