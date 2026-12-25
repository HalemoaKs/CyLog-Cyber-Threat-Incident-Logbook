import { api } from "../api.js";
import { el, field, select, card, badge, toast, today, TYPES, SEVERITIES } from "../ui.js";

const DRAFT = "cylog_report_draft";

export async function incidentFormPage(root, ctx) {
  root.append(el("h1", null, "Report a security incident"));
  const resultBox = el("div");

  let draft = {};
  try {
    draft = JSON.parse(localStorage.getItem(DRAFT)) || {};
  } catch (e) {
    draft = {};
  }

  const date = el("input", { type: "date", max: today(), value: draft.incident_date || today(), required: true });
  const type = select(TYPES, { placeholder: "Choose a type", value: draft.type });
  const severity = select(SEVERITIES, { placeholder: "Choose a severity", value: draft.severity });
  const description = el("textarea", { maxlength: "2000", required: true }, draft.description || "");
  const counter = el("small", null, "0 / 2000");
  const emailText = el("textarea", { placeholder: "From: ...\nSubject: ...\n\nBody..." }, draft.email_text || "");

  function updateCounter() {
    counter.textContent = description.value.length + " / 2000";
  }
  function saveDraft() {
    // kept in the browser so a failed save or expired session does not lose the text
    localStorage.setItem(DRAFT, JSON.stringify({
      incident_date: date.value, type: type.value, severity: severity.value,
      description: description.value, email_text: emailText.value
    }));
  }
  for (const node of [date, type, severity, description, emailText]) node.addEventListener("input", saveDraft);
  description.addEventListener("input", updateCounter);
  updateCounter();

  const submit = el("button", { class: "btn primary", type: "submit" }, "Submit report");
  const form = el("form", { novalidate: "", onsubmit: async (e) => {
    e.preventDefault();
    resultBox.replaceChildren();

    // same messages as the FSD validation table
    let problem = null;
    if (!date.value) problem = "Please fill in incident date.";
    else if (date.value > today()) problem = "The incident date cannot be in the future.";
    else if (!description.value.trim()) problem = "Please fill in description.";
    else if (description.value.length > 2000) problem = "Description is too long (maximum 2,000 characters).";
    else if (!type.value) problem = "Please fill in type.";
    else if (!severity.value) problem = "Please fill in severity.";
    if (problem) {
      resultBox.append(el("div", { class: "alert error" }, problem));
      return;
    }

    const body = { incident_date: date.value, description: description.value.trim(), type: type.value, severity: severity.value };
    if (emailText.value.trim()) body.email_text = emailText.value;

    submit.disabled = true;
    try {
      // FR-003 + FR-010: the report is always saved; it may be labeled Possible Phishing
      const created = await api("POST", "/api/incidents", body);
      localStorage.removeItem(DRAFT);
      showResult(created);
    } catch (err) {
      resultBox.append(el("div", { class: "alert error" }, err.message + " Your entries are kept so you can try again."));
    } finally {
      submit.disabled = false;
    }
  } },
    field("Incident date", date),
    field("Type", type),
    field("Severity", severity),
    field("Description", description, null),
    counter,
    el("details", null,
      el("summary", null, "Paste a suspicious email (optional)"),
      field("Email text", emailText, "Used only to check for phishing signs. A report is never blocked.")),
    el("div", { class: "btn-row" }, submit, el("a", { class: "btn", href: "/incidents" }, "Cancel")));

  function showResult(created) {
    const id = created.incident_id;
    const box = el("div", { class: "alert ok" },
      el("strong", null, "Incident #" + id + " was saved. "),
      created.message || "IT will review it.");
    if (created.phishing_label) {
      box.append(el("p", null, badge(created.phishing_label, "b-phish"), " Risk level: ", created.risk_level || "-"));
      if (Array.isArray(created.indicators) && created.indicators.length > 0) {
        box.append(el("ul", null, created.indicators.map((i) => el("li", null, i))));
      }
    }
    box.append(el("div", { class: "btn-row" },
      el("a", { class: "btn primary", href: "/incidents/" + id }, "View incident"),
      el("a", { class: "btn", href: "/incidents/new" }, "Report another")));
    resultBox.replaceChildren(box);
    form.hidden = true;
    toast("Report saved.", "ok");
  }

  root.append(card(null, form), resultBox);
}
