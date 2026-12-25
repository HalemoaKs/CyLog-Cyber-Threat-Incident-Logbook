import { api, session, resetCaches } from "../api.js";
import { el, field, passwordInput, icon, brandLogo, alertBox, setFieldError, clearFormErrors, toast } from "../ui.js";
import { mountLiquidPaint } from "../fluid-paint.js";

export async function loginPage(root, ctx) {
  let mode = "signin"; // "signin" | "register"

  const message = el("div");
  function showMessage(text, kind) {
    message.replaceChildren(alertBox(kind, text));
  }
  function clearMessage() {
    message.replaceChildren();
  }

  async function doLogin(emailVal, passVal) {
    const user = await api("POST", "/api/auth/login", { email: emailVal, password: passVal }, { noRedirect: true });
    session.set({ mode: "cookie", user_id: user.user_id, role: user.role, full_name: user.full_name });
    resetCaches();
    ctx.go("/");
  }

  // ----- Sign in form -----
  const loginEmail = el("input", { type: "email", autocomplete: "username", placeholder: "you@school.edu", required: true });
  const loginPassWrap = passwordInput({ autocomplete: "current-password", placeholder: "Enter your password", required: true });
  const signInBtn = el("button", { class: "btn primary", type: "submit", style: "width:100%" }, "Sign in");

  const signInForm = el("form", {
    novalidate: "",
    onsubmit: async (e) => {
      e.preventDefault();
      clearMessage();
      clearFormErrors(signInForm);

      const emailVal = loginEmail.value.trim();
      const passVal = loginPassWrap.input.value;
      if (!emailVal) {
        setFieldError(loginEmail, "Please fill in email.");
        loginEmail.focus();
        return;
      }
      if (!passVal) {
        setFieldError(loginPassWrap.input, "Please fill in password.");
        loginPassWrap.input.focus();
        return;
      }

      signInBtn.disabled = true;
      try {
        await doLogin(emailVal, passVal);
      } catch (err) {
        if (err && err.field === "email") setFieldError(loginEmail, err.message);
        else if (err && err.field === "password") setFieldError(loginPassWrap.input, err.message);
        else showMessage(err.message, "error");
      } finally {
        signInBtn.disabled = false;
      }
    }
  },
    field("Email address", loginEmail),
    field("Password", loginPassWrap),
    el("div", { class: "btn-row", style: "margin-top:1.1rem" }, signInBtn));

  // ----- Register form -----
  const regName = el("input", { type: "text", autocomplete: "name", placeholder: "Juan Dela Cruz", required: true });
  const regEmail = el("input", { type: "email", autocomplete: "email", placeholder: "you@school.edu", required: true });
  const regPassWrap = passwordInput({ autocomplete: "new-password", placeholder: "At least 8 characters", required: true });
  const regBtn = el("button", { class: "btn primary", type: "submit", style: "width:100%" }, "Create Reporter account");

  const registerForm = el("form", {
    novalidate: "",
    hidden: true,
    onsubmit: async (e) => {
      e.preventDefault();
      clearMessage();
      clearFormErrors(registerForm);

      const nameVal = regName.value.trim();
      const emailVal = regEmail.value.trim();
      const passVal = regPassWrap.input.value;

      if (!nameVal) { setFieldError(regName, "Please fill in full name."); regName.focus(); return; }
      if (!emailVal) { setFieldError(regEmail, "Please fill in email."); regEmail.focus(); return; }
      if (passVal.length < 8) { setFieldError(regPassWrap.input, "Password must be at least 8 characters."); regPassWrap.input.focus(); return; }

      regBtn.disabled = true;
      try {
        await api("POST", "/api/auth/register", { full_name: nameVal, email: emailVal, password: passVal }, { noRedirect: true });
        toast("Account created! Signing you in...", "ok");
        await doLogin(emailVal, passVal);
      } catch (err) {
        if (err && err.field === "full_name") setFieldError(regName, err.message);
        else if (err && err.field === "email") setFieldError(regEmail, err.message);
        else if (err && err.field === "password") setFieldError(regPassWrap.input, err.message);
        else showMessage(err.message, "error");
      } finally {
        regBtn.disabled = false;
      }
    }
  },
    field("Full name", regName),
    field("Email address", regEmail),
    field("Password", regPassWrap, "Minimum 8 characters. Stored securely with bcrypt."),
    el("div", { class: "btn-row", style: "margin-top:1.1rem" }, regBtn));

  // ----- Segmented Tabs -----
  const cardTitle = el("h2", null, "Welcome back");
  const cardSub = el("p", { class: "muted small-text", style: "margin:0" }, "Sign in to your CyLog workspace to report or manage incidents.");

  const tabSignIn = el("button", { type: "button", class: "tab-btn active", onclick: () => setMode("signin") }, "Sign in");
  const tabRegister = el("button", { type: "button", class: "tab-btn", onclick: () => setMode("register") }, "Create account");

  function setMode(next) {
    mode = next;
    clearMessage();
    tabSignIn.classList.toggle("active", mode === "signin");
    tabRegister.classList.toggle("active", mode === "register");
    signInForm.hidden = mode !== "signin";
    registerForm.hidden = mode !== "register";
    if (mode === "signin") {
      cardTitle.textContent = "Welcome back";
      cardSub.textContent = "Sign in to your CyLog workspace to report or manage incidents.";
      loginEmail.focus();
    } else {
      cardTitle.textContent = "Create an account";
      cardSub.textContent = "New accounts start with the Reporter role so you can submit incidents immediately.";
      regName.focus();
    }
  }

  // ----- Left Security Hero Panel -----
  const hero = el("section", { class: "auth-hero" },
    el("div", { class: "auth-hero-brand" },
      brandLogo(44),
      el("div", null,
        el("div", { class: "brand-title", style: "font-size:1.2rem" }, "CyLog"),
        el("span", { class: "brand-sub" }, "Cybersecurity Incident Logbook"))),
    el("div", { class: "auth-hero-copy" },
      el("h1", null, "Every security incident tracked from report to verified closure."),
      el("p", null, "Replace scattered emails and spreadsheets with one accountable logbook built for schools and small teams."),
      el("ul", { class: "auth-features" },
        el("li", null, icon("shield", 16), el("span", null, "Automatic phishing risk checks that flag threats without ever blocking a report")),
        el("li", null, icon("userCheck", 16), el("span", null, "Clear responder ownership, guided checklists, and response-time targets")),
        el("li", null, icon("lock", 16), el("span", null, "Two-person closure review with reporter confirmation and immutable audit history")))),
    el("div", { class: "auth-hero-foot" }, "Role-based access · Encrypted sessions · CSV audit exports"));

  // WebGL liquid blue paint backdrop with glossy marbled swirls & cursor ripples
  const fluidCanvas = el("canvas", { class: "auth-hero-canvas", "aria-hidden": "true" });
  hero.prepend(fluidCanvas);

  // ----- Right Auth Card -----
  const authCard = el("div", { class: "auth-card" },
    el("div", { class: "auth-card-head" }, cardTitle, cardSub),
    el("div", { class: "tabs auth-tabs", role: "tablist" }, tabSignIn, tabRegister),
    message,
    signInForm,
    registerForm);

  root.append(el("div", { class: "auth-split" }, hero, el("section", { class: "auth-panel" }, authCard)));
  mountLiquidPaint(fluidCanvas, hero);
}
