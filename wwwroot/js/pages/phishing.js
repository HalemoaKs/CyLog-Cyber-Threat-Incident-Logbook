import { api } from "../api.js";
import { el, field, select, card, icon, alertBox, setFieldError, clearFormErrors, emptyState, toast, today, SEVERITIES } from "../ui.js";

// FR-010 / FR-011: Standalone phishing email checker + prefilled incident conversion
export async function phishingPage(root, ctx) {
  root.append(el("div", { class: "page-header" },
    el("div", null,
      el("h1", null, "Email phishing checker"),
      el("p", { class: "page-subtitle" }, "Paste a suspicious email to inspect risk indicators and optionally convert it into an incident ticket."))));

  const sender = el("input", { type: "text", placeholder: "support@paypa1-secure.com" });
  const subject = el("input", { type: "text", placeholder: "URGENT: Verify your payroll login now" });
  const body = el("textarea", { placeholder: "Paste the full email body (headers, links, greeting)...", style: "min-height:190px" });

  const resultPanel = el("div", null,
    card("Analysis result", emptyState({
      iconName: "shield",
      title: "Ready to analyze",
      text: "Paste an email on the left and click \"Analyze email\" to inspect urgency cues, suspicious links, and look-alike domains."
    })));

  const analyzeBtn = el("button", { class: "btn primary", type: "submit" }, icon("shield", 15), "Analyze email");

  const form = el("form", {
    novalidate: "",
    onsubmit: async (e) => {
      e.preventDefault();
      clearFormErrors(form);
      if (body.value.trim().length < 20) {
        setFieldError(body, "Paste the full email text to analyze (at least 20 characters).");
        body.focus();
        return;
      }
      analyzeBtn.disabled = true;
      try {
        const result = await api("POST", "/api/phishing/analyze", {
          sender: sender.value.trim(),
          subject: subject.value.trim(),
          body: body.value
        });
        renderResult(result);
      } catch (err) {
        resultPanel.replaceChildren(card("Analysis result", alertBox("error", err.message)));
      } finally {
        analyzeBtn.disabled = false;
      }
    }
  },
    field("Sender address (optional)", sender),
    field("Subject line (optional)", subject),
    field("Email text", body, "Sensitive details are masked automatically; analysis runs locally with no external sharing."),
    el("div", { class: "btn-row" }, analyzeBtn));

  function renderResult(result) {
    const level = result.risk_level || "Low";
    const key = level.toLowerCase();
    const indicators = Array.isArray(result.indicators) ? result.indicators : [];
    const score = result.score !== undefined ? Number(result.score) : 0;
    const scorePct = Math.min(100, Math.max(8, score * 12));

    const banner = el("div", { class: "risk-banner risk-" + key },
      el("div", { class: "risk-header" },
        el("span", { class: "risk-level" },
          icon(level === "High" ? "alertTriangle" : (level === "Medium" ? "info" : "checkCircle"), 20),
          level + " risk"),
        el("strong", { class: "small-text" }, "Score: " + score)),
      el("div", { class: "bar-track", style: "background:rgba(255,255,255,.65);margin-bottom:.65rem" },
        el("div", { class: "bar-fill sev-" + key, style: "width:" + scorePct + "%" })),
      indicators.length > 0
        ? el("div", null,
            el("div", { class: "small-text", style: "font-weight:600;margin-bottom:.35rem" }, "Flagged indicators:"),
            el("div", { class: "indicator-chips" },
              indicators.map((i) => el("span", { class: "indicator-chip" }, icon("alertTriangle", 12), i))))
        : el("p", { class: "small-text", style: "margin:0" }, "No rule-based phishing signs were detected."),
      el("p", { class: "small-text", style: "margin-top:.65rem;opacity:.9" },
        result.disclaimer || "Guidance only. Report anything you are unsure about."));

    // FR-011: Prefilled conversion section where user can review/adjust severity, date, and description
    const mappedSeverity = SEVERITIES.includes(level) ? level : "Medium";
    const convDate = el("input", { type: "date", max: today(), value: today() });
    const convSeverity = select(SEVERITIES, { value: mappedSeverity });
    const defaultDesc = subject.value.trim()
      ? "Suspicious email reported: \"" + subject.value.trim() + "\""
      : "Suspicious email analyzed (" + level + " risk).";
    const convDesc = el("textarea", { style: "min-height:78px" }, defaultDesc);

    const convertBtn = el("button", {
      type: "button",
      class: "btn primary",
      onclick: async () => {
        convertBtn.disabled = true;
        try {
          const payload = {
            incident_date: convDate.value || today(),
            severity: convSeverity.value,
            description: convDesc.value.trim() || defaultDesc
          };
          const created = await api("POST", "/api/phishing/" + result.analysis_id + "/convert", payload);
          toast("Incident #" + created.incident_id + " created.", "ok");
          ctx.go("/incidents/" + created.incident_id);
        } catch (err) {
          toast(err.message, "error");
          convertBtn.disabled = false;
        }
      }
    }, icon("plus", 15), "Create incident from analysis");

    resultPanel.replaceChildren(card("Analysis result",
      banner,
      el("h3", null, "Report as incident (prefilled)"),
      el("div", { class: "grid grid-2" },
        field("Incident date", convDate),
        field("Severity", convSeverity, "Prefilled from risk level; you can adjust.")),
      field("Incident description", convDesc),
      el("div", { class: "btn-row" },
        convertBtn,
        el("a", { class: "btn", href: "/incidents/new" }, "Open blank form"))));
  }

  root.append(el("div", { class: "grid grid-2" }, card("Email to inspect", form), resultPanel));
}
