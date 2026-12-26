import { api } from "../api.js";
import { el, field, select, card, icon, badge, alertBox, setFieldError, clearFormErrors, toast, today, TYPES, SEVERITIES } from "../ui.js";

const DRAFT = "cylog_report_draft";

export function clearReportDraft() {
  sessionStorage.removeItem(DRAFT);
}

// Discard legacy drafts which have no verifiable owner.
localStorage.removeItem(DRAFT);

export function retainOwnerDraft(userId) {
  try {
    const draft = JSON.parse(sessionStorage.getItem(DRAFT));
    if (draft?.owner === userId) return draft;
  } catch { /* Discard malformed drafts. */ }
  clearReportDraft();
  return {};
}
const SLA_HINTS = { Low: "3 days", Medium: "1 day", High: "4 hrs", Critical: "1 hr" };

export async function incidentFormPage(root, ctx) {
  root.append(el("div", { class: "page-header" },
    el("div", null,
      el("h1", null, "Report a security incident"),
      el("p", { class: "page-subtitle" }, "Submit suspicious emails, malware alerts, lost devices, or account compromises in under a minute.")),
    el("div", { class: "header-actions" },
      el("a", { class: "btn small", href: "/incidents" }, icon("arrowLeft", 14), "Back to incidents"))));

  const resultBox = el("div");

  const draft = retainOwnerDraft(ctx.me.user_id);

  const date = el("input", { type: "date", max: today(), value: draft.incident_date || today(), required: true });
  const type = select(TYPES, { placeholder: "Choose incident type", value: draft.type });
  let selectedSeverity = draft.severity || "";

  // Visual Severity Picker Cards (Jakob's Law: clear visual urgency)
  const sevErrorHolder = el("div");
  const sevOptions = SEVERITIES.map((sev) => {
    const key = sev.toLowerCase();
    const radio = el("input", {
      type: "radio",
      name: "severity",
      value: sev,
      checked: selectedSeverity === sev,
      onchange: () => {
        selectedSeverity = sev;
        updateSeverityCards();
        sevErrorHolder.replaceChildren();
        saveDraft();
      }
    });
    const label = el("label", { class: "sev-option opt-" + key + (selectedSeverity === sev ? " selected" : "") },
      radio,
      el("span", { class: "sev-option-title" }, el("span", { class: "sev-dot " + key }), sev),
      el("span", { class: "sev-option-sla" }, "Target: " + SLA_HINTS[sev]));
    return { sev, label };
  });

  function updateSeverityCards() {
    for (const item of sevOptions) {
      item.label.classList.toggle("selected", item.sev === selectedSeverity);
    }
  }

  const severityField = el("div", { class: "field" },
    el("span", { class: "label" }, el("span", null, "Severity"), el("span", { class: "muted", style: "font-weight:400;font-size:.78rem" }, "How urgent is the impact?")),
    el("div", { class: "severity-picker", role: "radiogroup", "aria-label": "Severity" }, sevOptions.map((o) => o.label)),
    sevErrorHolder);

  const counter = el("span", { class: "muted", style: "font-weight:400;font-size:.78rem" }, "0 / 2,000");
  const description = el("textarea", {
    maxlength: "2000",
    placeholder: "Describe what happened, which device or account was involved, and any suspicious links or attachments...",
    style: "min-height:120px",
    required: true
  }, draft.description || "");

  const emailText = el("textarea", {
    placeholder: "From: ...\nSubject: ...\n\nPaste the full suspicious email here...",
    style: "min-height:110px"
  }, "");

  const draftHint = el("span", { class: "muted small-text" }, "");

  function updateCounter() {
    counter.textContent = description.value.length.toLocaleString() + " / 2,000";
  }
  function saveDraft() {
    sessionStorage.setItem(DRAFT, JSON.stringify({
      owner: ctx.me.user_id,
      incident_date: date.value,
      type: type.value,
      severity: selectedSeverity,
      description: description.value
    }));
    draftHint.textContent = "Draft saved in this tab. Pasted email is excluded.";
  }

  for (const node of [date, type, description, emailText]) node.addEventListener("input", saveDraft);
  description.addEventListener("input", updateCounter);
  updateCounter();

  const submit = el("button", { class: "btn primary", type: "submit" }, icon("shield", 15), "Submit report");

  const form = el("form", {
    novalidate: "",
    onsubmit: async (e) => {
      e.preventDefault();
      resultBox.replaceChildren();
      clearFormErrors(form);
      sevErrorHolder.replaceChildren();

      let firstBad = null;
      if (!date.value) { setFieldError(date, "Please fill in incident date."); firstBad = firstBad || date; }
      else if (date.value > today()) { setFieldError(date, "The incident date cannot be in the future."); firstBad = firstBad || date; }

      if (!type.value) { setFieldError(type, "Please fill in type."); firstBad = firstBad || type; }
      if (!selectedSeverity) {
        sevErrorHolder.replaceChildren(el("small", { class: "field-error", role: "alert" }, "Please fill in severity."));
        firstBad = firstBad || sevOptions[0].label;
      }
      if (!description.value.trim()) { setFieldError(description, "Please fill in description."); firstBad = firstBad || description; }
      else if (description.value.length > 2000) { setFieldError(description, "Description is too long (maximum 2,000 characters)."); firstBad = firstBad || description; }

      if (firstBad) {
        if (firstBad.focus) firstBad.focus();
        return;
      }

      const body = {
        incident_date: date.value,
        description: description.value.trim(),
        type: type.value,
        severity: selectedSeverity
      };
      if (emailText.value.trim()) body.email_text = emailText.value;

      submit.disabled = true;
      try {
        const created = await api("POST", "/api/incidents", body);
        clearReportDraft();
        showResult(created);
      } catch (err) {
        if (err && err.field === "incident_date") setFieldError(date, err.message);
        else if (err && err.field === "type") setFieldError(type, err.message);
        else if (err && err.field === "description") setFieldError(description, err.message);
        else if (err && err.field === "severity") sevErrorHolder.replaceChildren(el("small", { class: "field-error" }, err.message));
        else resultBox.replaceChildren(alertBox("error", err.message + " Your entries are kept so you can try again."));
      } finally {
        submit.disabled = false;
      }
    }
  },
    el("div", { class: "grid grid-2" },
      field("Incident date", date, "Cannot be in the future (PH time)."),
      field("Incident type", type)),
    severityField,
    field("Description", description, null, counter),
    el("details", { class: "collapsible", open: Boolean(draft.email_text) },
      el("summary", null, icon("mail", 15), "Paste a suspicious email (optional)"),
      field("Email content", emailText, "Automatically scanned for phishing signs. Personal details are masked and reports are never blocked.")),
    el("div", { class: "btn-row" },
      submit,
      el("a", { class: "btn", href: "/incidents" }, "Cancel"),
      el("span", { class: "spacer" }),
      draftHint));

  function showResult(created) {
    const id = created.incident_id;
    const extras = [];
    if (created.phishing_label) {
      extras.push(el("div", { style: "margin-top:.6rem;display:flex;align-items:center;gap:.5rem;flex-wrap:wrap" },
        badge(created.phishing_label, "b-phish", "shield"),
        el("span", { class: "small-text" }, "Risk level: " + (created.risk_level || "-"))));
      if (Array.isArray(created.indicators) && created.indicators.length > 0) {
        extras.push(el("div", { class: "indicator-chips" },
          created.indicators.map((i) => el("span", { class: "indicator-chip" }, icon("alertTriangle", 12), i))));
      }
    }
    const box = alertBox("ok",
      el("div", { style: "font-weight:700;font-size:1rem;margin-bottom:.25rem" }, "Incident #" + id + " submitted"),
      el("p", null, created.message || "Your report has been logged as Open and queued for IT Staff review."),
      extras,
      el("div", { class: "btn-row" },
        el("a", { class: "btn primary small", href: "/incidents/" + id }, "View incident #" + id),
        el("a", { class: "btn small", href: "/incidents/new" }, "Report another")));
    resultBox.replaceChildren(box);
    formCard.hidden = true;
    toast("Incident #" + id + " saved.", "ok");
  }

  const formCard = card(null, form);

  const guideCard = el("aside", { class: "ticket-sidebar" },
    card("Quick reporting guide",
      el("p", { class: "muted small-text" }, "Not sure whether something is an attack? Report it anyway—CyLog never blocks submissions."),
      el("h3", null, "Picking a severity"),
      el("dl", { class: "meta-list", style: "grid-template-columns:76px 1fr" },
        el("dt", null, "Critical"), el("dd", { class: "small-text" }, "Active breach, ransomware, or system outage (1 hr target)"),
        el("dt", null, "High"), el("dd", { class: "small-text" }, "Compromised account, stolen laptop, or targeted phishing (4 hr target)"),
        el("dt", null, "Medium"), el("dd", { class: "small-text" }, "Suspicious email received or blocked malware alert (1 day target)"),
        el("dt", null, "Low"), el("dd", { class: "small-text" }, "Minor policy concern or general inquiry (3 day target)")),
      el("div", { style: "margin-top:1rem;padding-top:.85rem;border-top:1px solid var(--border)" },
        el("p", { class: "muted small-text", style: "margin-bottom:.5rem" }, "Want to check an email before reporting?"),
        el("a", { class: "btn small", href: "/phishing", style: "width:100%" }, icon("mail", 14), "Open Email checker"))));

  root.append(resultBox, el("div", { class: "form-layout" }, formCard, guideCard));
}
