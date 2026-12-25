import { api } from "../api.js";
import { el, field, card, badge, toast } from "../ui.js";

// FR-010 / FR-011: POST /api/phishing/analyze and POST /api/phishing/{analysis_id}/convert
export async function phishingPage(root, ctx) {
  root.append(el("h1", null, "Email checker"));
  root.append(el("p", { class: "muted" }, "Paste a suspicious email to see why it may be phishing. This is guidance only. Report anything you are unsure about."));

  const sender = el("input", { type: "text", placeholder: "support@example.com" });
  const subject = el("input", { type: "text" });
  const body = el("textarea", { placeholder: "Paste the full email text here", style: "min-height:160px" });
  const resultBox = el("div");

  const btn = el("button", { class: "btn primary", type: "submit" }, "Check email");
  const form = el("form", { onsubmit: async (e) => {
    e.preventDefault();
    resultBox.replaceChildren();
    if (body.value.trim().length < 20) {
      resultBox.append(el("div", { class: "alert error" }, "Paste the full email text to analyze."));
      return;
    }
    btn.disabled = true;
    try {
      const result = await api("POST", "/api/phishing/analyze", { sender: sender.value.trim(), subject: subject.value.trim(), body: body.value });
      showResult(result);
    } catch (err) {
      resultBox.append(el("div", { class: "alert error" }, err.message));
    } finally {
      btn.disabled = false;
    }
  } },
    field("Sender (optional)", sender),
    field("Subject (optional)", subject),
    field("Email text", body),
    el("div", { class: "btn-row" }, btn));

  function showResult(result) {
    const level = result.risk_level || "-";
    const cls = level === "High" ? "error" : level === "Medium" ? "warn" : "ok";
    const box = el("div", { class: "alert " + cls },
      el("div", { class: "risk" }, "Risk level: " + level + (result.score !== undefined ? " (score " + result.score + ")" : "")));
    const indicators = Array.isArray(result.indicators) ? result.indicators : [];
    if (indicators.length > 0) box.append(el("p", null, "Why:"), el("ul", null, indicators.map((i) => el("li", null, i))));
    else box.append(el("p", null, "No phishing signs were found."));
    box.append(el("p", { class: "small-text" }, result.disclaimer || "Guidance only. Report anything you are unsure about."));

    const reportBtn = el("button", { class: "btn primary", onclick: async () => {
      reportBtn.disabled = true;
      try {
        // FR-011: create an incident from the analysis (High risk gives High severity)
        const created = await api("POST", "/api/phishing/" + result.analysis_id + "/convert");
        toast("Incident #" + created.incident_id + " created.", "ok");
        ctx.go("/incidents/" + created.incident_id);
      } catch (err) {
        toast(err.message, "error");
        reportBtn.disabled = false;
      }
    } }, "Report as incident");
    box.append(el("div", { class: "btn-row" }, reportBtn, el("a", { class: "btn", href: "/incidents/new" }, "Report manually")));
    resultBox.replaceChildren(box);
  }

  root.append(card(null, form), resultBox);
}
