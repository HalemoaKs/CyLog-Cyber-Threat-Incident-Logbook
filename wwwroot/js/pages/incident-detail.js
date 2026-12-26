import { api, list, loadUsers, nameOf, isStaff } from "../api.js";
import { el, clear, field, select, card, icon, avatar, userChip, badge, sevBadge, statusBadge, fmtDateTime, timeTag, alertBox, loadingState, emptyState, confirmModal, showError, toast, run, STATUSES, OUTCOMES } from "../ui.js";

function textarea(value, placeholder) {
  return el("textarea", { placeholder: placeholder || "" }, value || "");
}

function lifecycleStepper(currentStatus) {
  const idx = STATUSES.indexOf(currentStatus);
  const steps = STATUSES.map((st, i) => {
    const done = i < idx || (currentStatus === "Closed" && i === idx);
    const current = i === idx && currentStatus !== "Closed";
    return el("div", { class: "step" + (done ? " done" : "") + (current ? " current" : "") },
      el("span", { class: "step-circle" }, done ? icon("check", 13) : String(i + 1)),
      el("span", { class: "step-label" }, st));
  });
  return el("div", { class: "stepper", "aria-label": "Incident lifecycle progress" }, steps);
}

export async function incidentDetailPage(root, ctx) {
  const id = Number(ctx.params[0]);
  const me = ctx.me;
  const holder = el("div");
  root.append(holder);

  // Keep the version on the rendered snapshot, including across two-step resolution.
  function edit(inc, method, path, body) {
    return api(method, path, body, {
      ifMatch: inc.version,
      onVersion: version => { inc.version = version; }
    });
  }

  async function load() {
    clear(holder);
    holder.append(loadingState("Loading incident #" + id + "..."));

    let inc, version;
    let users;
    try {
      [inc, users] = await Promise.all([
        api("GET", "/api/incidents/" + id, null, { onVersion: tag => { version = tag; } }),
        isStaff(me.role) ? loadUsers().catch(() => []) : Promise.resolve([])
      ]);
    } catch (err) {
      clear(holder);
      holder.append(el("p", null, el("a", { class: "btn small", href: "/incidents" }, icon("arrowLeft", 14), "Back to incidents")));
      showError(holder, err);
      return;
    }
    clear(holder);
    inc.version = version;
    build(inc, users);
  }

  function build(inc, users) {
    const staff = isStaff(me.role);
    const admin = me.role === "Administrator";
    const closed = inc.status === "Closed";
    const assignee = inc.assigned_to !== null && inc.assigned_to !== undefined && Number(inc.assigned_to) === Number(me.user_id);
    const canWork = (assignee || admin) && !closed;
    const own = Number(inc.reported_by) === Number(me.user_id);
    const overdue = inc.status === "Open" && inc.respond_by && new Date(inc.respond_by) < new Date();

    // ----- Header -----
    holder.append(el("div", { class: "page-header" },
      el("div", null,
        el("div", { class: "header-row", style: "margin-bottom:.25rem" },
          el("h1", null, "Incident #" + inc.incident_id),
          sevBadge(inc.severity),
          statusBadge(inc.status),
          inc.phishing_label && inc.phishing_label !== "None" ? badge("Possible Phishing", "b-phish", "shield") : null,
          overdue ? badge("Overdue", "b-overdue", "clock") : null),
        el("p", { class: "page-subtitle", style: "margin:0" },
          inc.type + " · Reported on " + inc.incident_date + (inc.created_at ? " · Created " + fmtDateTime(inc.created_at) : ""))),
      el("div", { class: "header-actions" },
        el("a", { class: "btn small", href: "/incidents" }, icon("arrowLeft", 14), "All incidents"))));

    // ----- Visual Lifecycle Stepper -----
    holder.append(lifecycleStepper(inc.status));

    if (closed) {
      holder.append(alertBox("info", el("strong", null, "Closed & read-only. "), "This incident has completed closure review and cannot be edited."));
    }

    // ----- 2-Column Ticket Layout -----
    const mainCol = el("div");
    const sideCol = el("aside", { class: "ticket-sidebar" });

    // Main: Description & Optional Pasted Email
    const descChildren = [el("div", { class: "description-box" }, inc.description)];
    if (inc.email_text) {
      descChildren.push(
        el("h3", null, "Attached email text (sensitive data masked)"),
        el("div", { class: "description-box", style: "font-family:ui-monospace,SFMono-Regular,Consolas,monospace;font-size:.82rem" }, inc.email_text));
    }
    mainCol.append(el("section", { class: "card" },
      el("div", { class: "card-header" }, el("h2", null, icon("fileText", 16), "Incident report")),
      descChildren));

    // Main: Reporter Fix Confirmation (FR-014)
    if (own && inc.status === "Resolved") {
      mainCol.append(feedbackCard(inc));
    }

    // Main: Resolution Summary (when already filled & Resolved or Closed)
    if (inc.resolution_outcome && (inc.status === "Resolved" || inc.status === "Closed")) {
      mainCol.append(resolutionSummaryCard(inc));
    }

    // Main: Active Resolution Editor (FR-006)
    if (staff && canWork && inc.status === "Investigating") {
      mainCol.append(resolutionCard(inc));
    }

    // Main: Administrator Closure Review (FR-013)
    if (admin && inc.status === "Resolved") {
      mainCol.append(closureCard(inc));
    }

    // Main: Tabbed Activity Hub (Notes / Checklist / Audit History) for staff
    if (staff) {
      mainCol.append(activityHub(inc, users, canWork));
    }

    // Sidebar: Workflow Action Card
    if (staff && !closed) {
      sideCol.append(statusCard(inc, canWork));
      sideCol.append(assignmentCard(inc, users));
    }
    if (staff && inc.phishing_label === "Possible Phishing") {
      sideCol.append(phishingCard(inc, closed));
    }
    sideCol.append(metadataCard(inc, users));

    holder.append(el("div", { class: "ticket-layout" }, mainCol, sideCol));
  }

  function metadataCard(inc, users) {
    const dl = el("dl", { class: "meta-list" });
    const addRow = (label, value) => {
      if (value === null || value === undefined || value === "") return;
      dl.append(el("dt", null, label), el("dd", null, value));
    };

    addRow("Reported by", isStaff(me.role) ? userChip(nameOf(users, inc.reported_by)) : (Number(inc.reported_by) === Number(me.user_id) ? userChip(me.full_name) : "User #" + inc.reported_by));
    addRow("Assigned to", isStaff(me.role) ? userChip(nameOf(users, inc.assigned_to)) : (inc.assigned_to ? "Responder #" + inc.assigned_to : el("span", { class: "muted" }, "Unassigned")));
    addRow("Incident date", inc.incident_date);
    if (inc.respond_by) addRow("Respond by", el("span", { title: fmtDateTime(inc.respond_by) }, fmtDateTime(inc.respond_by)));
    if (inc.phishing_label && inc.phishing_label !== "None") {
      addRow("Phishing review", badge(inc.phishing_review || "Unreviewed", "b-phish"));
    }
    if (inc.reporter_feedback && inc.reporter_feedback !== "Not asked") {
      addRow("Reporter says", badge(inc.reporter_feedback, inc.reporter_feedback === "Fixed" ? "st-resolved" : "st-investigating"));
    }
    if (inc.closed_by) addRow("Closed by", isStaff(me.role) ? userChip(nameOf(users, inc.closed_by)) : "Admin #" + inc.closed_by);
    if (inc.closure_note) addRow("Closure note", inc.closure_note);
    if (inc.duplicate_of) addRow("Duplicate of", el("a", { class: "id-link", href: "/incidents/" + inc.duplicate_of }, "Incident #" + inc.duplicate_of));
    if (inc.updated_at) addRow("Last updated", timeTag(inc.updated_at));
    if (inc.closed_at) addRow("Closed", timeTag(inc.closed_at));

    return el("section", { class: "card" },
      el("div", { class: "card-header" }, el("h2", null, icon("info", 16), "Details")),
      dl);
  }

  function resolutionSummaryCard(inc) {
    const dl = el("dl", { class: "meta-list" });
    dl.append(el("dt", null, "Outcome"), el("dd", null, badge(inc.resolution_outcome, "st-resolved")));
    if (inc.escalated_to) dl.append(el("dt", null, "Escalated to"), el("dd", null, inc.escalated_to));
    if (inc.duplicate_of) dl.append(el("dt", null, "Duplicate of"), el("dd", null, el("a", { class: "id-link", href: "/incidents/" + inc.duplicate_of }, "#" + inc.duplicate_of)));
    if (inc.resolution_summary) dl.append(el("dt", null, "What happened"), el("dd", { style: "white-space:pre-wrap" }, inc.resolution_summary));
    if (inc.action_taken) dl.append(el("dt", null, "Action taken"), el("dd", { style: "white-space:pre-wrap" }, inc.action_taken));
    if (inc.root_cause) dl.append(el("dt", null, "Root cause"), el("dd", { style: "white-space:pre-wrap" }, inc.root_cause));
    return el("section", { class: "card" },
      el("div", { class: "card-header" }, el("h2", null, icon("checkCircle", 16), "Resolution record")),
      dl);
  }

  // FR-004: Assignment card
  function assignmentCard(inc, users) {
    const responders = users.filter((u) => (u.role === "IT Staff" || u.role === "Administrator") && u.is_active !== false);
    const control = responders.length > 0
      ? select(responders.map((u) => ({ value: u.user_id, label: u.full_name + " (" + u.role + ")" })), { placeholder: "Choose a responder", value: inc.assigned_to })
      : el("input", { type: "number", min: "1", placeholder: "Responder user ID", value: inc.assigned_to });
    const btn = el("button", {
      type: "button",
      class: "btn primary small",
      style: "width:100%",
      onclick: () => {
        if (!control.value) {
          toast("Choose a responder first.", "error");
          return;
        }
        run(btn, () => edit(inc, "PUT", "/api/incidents/" + inc.incident_id + "/assignment", { assigned_to: Number(control.value) }), "Responder assigned.", load);
      }
    }, icon("userCheck", 14), "Save assignment");

    return el("section", { class: "card" },
      el("div", { class: "card-header" }, el("h2", null, icon("userCheck", 16), "Responder")),
      field("Assigned responder", control),
      el("div", { class: "btn-row" }, btn));
  }

  // FR-005: Status workflow card
  function statusCard(inc, canWork) {
    const box = el("section", { class: "card" },
      el("div", { class: "card-header" }, el("h2", null, icon("activity", 16), "Next step")));

    if (!canWork) {
      box.append(el("p", { class: "muted small-text" }, "Only the assigned responder or an Administrator can move the status forward."));
      return box;
    }

    if (inc.status === "Open") {
      if (inc.assigned_to === null || inc.assigned_to === undefined) {
        box.append(alertBox("warn", "Assign a responder below before starting investigation."));
      } else {
        const btn = el("button", {
          type: "button",
          class: "btn primary",
          style: "width:100%",
          onclick: () => run(btn,
            () => edit(inc, "PATCH", "/api/incidents/" + inc.incident_id + "/status", { status: "Investigating" }),
            "Status moved to Investigating.", load)
        }, icon("activity", 15), "Start investigating");
        box.append(el("p", { class: "muted small-text" }, "Begin triage and unlock the resolution form."), btn);
      }
    } else if (inc.status === "Investigating") {
      box.append(el("p", { class: "muted small-text" }, "Complete the Resolution section on the left to move this incident to Resolved."));
    } else if (inc.status === "Resolved") {
      const btn = el("button", {
        type: "button",
        class: "btn danger-outline small",
        style: "width:100%",
        onclick: async () => {
          const reason = await confirmModal({
            title: "Return to Investigating?",
            message: "Use this if the issue came back or needs more investigation.",
            confirmText: "Return incident",
            confirmKind: "danger",
            requireInput: true,
            inputLabel: "Reason (required)",
            inputPlaceholder: "Explain why this incident is being reopened..."
          });
          if (!reason) return;
          await run(btn, () => edit(inc, "PATCH", "/api/incidents/" + inc.incident_id + "/status", { status: "Investigating", reason: reason }),
            "Returned to Investigating.", load);
        }
      }, "Return to Investigating");
      box.append(el("p", { class: "muted small-text" }, "Waiting for Administrator closure review. If the problem returns, send it back to Investigating."), btn);
    }
    return box;
  }

  // FR-006: Resolution editor
  function resolutionCard(inc) {
    const outcome = select(OUTCOMES, { placeholder: "Choose an outcome", value: inc.resolution_outcome });
    const summary = textarea(inc.resolution_summary, "Briefly summarize what happened");
    const action = textarea(inc.action_taken, "Describe the steps taken to contain or fix it");
    const cause = textarea(inc.root_cause, "Identify the underlying root cause");
    const escalated = el("input", { type: "text", value: inc.escalated_to, placeholder: "e.g., ISP, software vendor, or authority" });
    const duplicate = el("input", { type: "number", min: "1", value: inc.duplicate_of, placeholder: "Existing incident ID" });
    const escalatedField = field("Escalated to", escalated, "Who it was handed to (required for Escalated)");
    const duplicateField = field("Duplicate of incident ID", duplicate, "Required when outcome is Duplicate");

    function toggle() {
      escalatedField.hidden = outcome.value !== "Escalated";
      duplicateField.hidden = outcome.value !== "Duplicate";
    }
    outcome.addEventListener("change", toggle);
    toggle();

    function payload(forResolve) {
      if (!outcome.value) throw new Error("Choose a resolution outcome before marking Resolved.");
      if (forResolve && (!summary.value.trim() || !action.value.trim() || !cause.value.trim())) {
        throw new Error("Enter the resolution details before marking Resolved.");
      }
      const body = {
        resolution_outcome: outcome.value,
        resolution_summary: summary.value.trim(),
        action_taken: action.value.trim(),
        root_cause: cause.value.trim()
      };
      if (outcome.value === "Escalated") {
        if (!escalated.value.trim()) throw new Error("Enter who the incident was escalated to.");
        body.escalated_to = escalated.value.trim();
      }
      if (outcome.value === "Duplicate") {
        if (!duplicate.value) throw new Error("Enter the incident this is a duplicate of.");
        body.duplicate_of = Number(duplicate.value);
      }
      return body;
    }

    const url = "/api/incidents/" + inc.incident_id;
    const saveBtn = el("button", {
      type: "button",
      class: "btn",
      onclick: () => run(saveBtn, () => edit(inc, "PUT", url + "/resolution", payload(false)), "Resolution draft saved.", load)
    }, "Save draft");

    const resolveBtn = el("button", {
      type: "button",
      class: "btn primary",
      onclick: () => run(resolveBtn, async () => {
        await edit(inc, "PUT", url + "/resolution", payload(true));
        await edit(inc, "PATCH", url + "/status", { status: "Resolved" });
      }, "Marked Resolved. Waiting for closure review.", load)
    }, icon("checkCircle", 15), "Save & mark Resolved");

    return el("section", { class: "card" },
      el("div", { class: "card-header" }, el("h2", null, icon("checkCircle", 16), "Record resolution")),
      field("Resolution outcome", outcome),
      escalatedField,
      duplicateField,
      field("What happened", summary),
      field("Action taken", action),
      field("Root cause", cause),
      el("div", { class: "btn-row" }, resolveBtn, saveBtn));
  }

  // FR-013: Administrator closure review
  function closureCard(inc) {
    const url = "/api/incidents/" + inc.incident_id + "/closure-review";
    const note = textarea("", "Optional review note (required if self-closing your own resolved incident)");

    const approveBtn = el("button", {
      type: "button",
      class: "btn primary",
      onclick: async () => {
        const ok = await confirmModal({
          title: "Approve closure?",
          message: "Closed incidents become permanently read-only and recorded under your account.",
          confirmText: "Approve & close",
          confirmKind: "primary"
        });
        if (!ok) return;
        await run(approveBtn, () => edit(inc, "POST", url, { decision: "approve", closure_note: note.value.trim() }), "Incident closed.", load);
      }
    }, icon("lock", 14), "Approve & close");

    const returnBtn = el("button", {
      type: "button",
      class: "btn danger-outline",
      onclick: async () => {
        const reason = await confirmModal({
          title: "Return to Investigating?",
          message: "Send this incident back to the responder with clear feedback on what is missing.",
          confirmText: "Return incident",
          confirmKind: "danger",
          requireInput: true,
          inputLabel: "Reason for returning (required)",
          inputPlaceholder: "e.g., Root cause needs more detail..."
        });
        if (!reason) return;
        await run(returnBtn, () => edit(inc, "POST", url, { decision: "return", reason: reason }), "Returned to Investigating.", load);
      }
    }, "Return to Investigating");

    return el("section", { class: "card", style: "border-color:var(--brand-border)" },
      el("div", { class: "card-header" }, el("h2", null, icon("lock", 16), "Administrator closure review")),
      alertBox("info",
        el("strong", null, "Reporter feedback: " + (inc.reporter_feedback || "Not asked") + ". "),
        "Fixed, Mitigated, and Escalated incidents require reporter confirmation (or 3 days without a response) before closing."),
      field("Closure note", note),
      el("div", { class: "btn-row" }, approveBtn, returnBtn));
  }

  // FR-014: Reporter fix confirmation
  function feedbackCard(inc) {
    const answered = inc.reporter_feedback === "Fixed" || inc.reporter_feedback === "Not fixed";
    if (answered) {
      return alertBox("ok", el("strong", null, "Feedback recorded: "), "You answered \"" + inc.reporter_feedback + "\". Thank you.");
    }
    const comment = textarea("", "Optional comment (especially helpful if the issue is still happening)");
    const radios = ["Fixed", "Not fixed"].map((value) =>
      el("label", { class: "radio-card" }, el("input", { type: "radio", name: "answer", value: value }), el("span", null, value)));

    const btn = el("button", {
      type: "button",
      class: "btn primary",
      onclick: () => {
        const picked = radios.map((r) => r.querySelector("input")).find((i) => i.checked);
        if (!picked) {
          toast("Choose Fixed or Not fixed.", "error");
          return;
        }
        run(btn, () => edit(inc, "POST", "/api/incidents/" + inc.incident_id + "/feedback", { answer: picked.value, comment: comment.value.trim() }),
          "Thank you for your confirmation.", load);
      }
    }, icon("check", 15), "Submit confirmation");

    return el("section", { class: "card", style: "border-color:var(--ok-border)" },
      el("div", { class: "card-header" }, el("h2", null, icon("checkCircle", 16), "Is your problem fixed?")),
      el("p", { class: "muted small-text" }, "IT marked this incident Resolved. Confirm whether the issue is resolved; choosing \"Not fixed\" automatically reopens it for IT."),
      el("div", { class: "radio-row" }, radios),
      field("Comment (optional)", comment),
      el("div", { class: "btn-row" }, btn));
  }

  // FR-015: Possible Phishing review card
  function phishingCard(inc, closed) {
    const box = el("section", { class: "card", style: "border-color:var(--purple-border)" },
      el("div", { class: "card-header" },
        el("h2", null, icon("shield", 16), "Phishing review"),
        badge(inc.phishing_review || "Unreviewed", "b-phish")),
      el("p", { class: "muted small-text" }, "Confirm or dismiss the automated Possible Phishing flag. The ticket and its audit history remain intact."));
    if (closed) return box;

    const send = (review) => edit(inc, "PATCH", "/api/incidents/" + inc.incident_id + "/phishing-review", { review: review });
    const confirmBtn = el("button", { type: "button", class: "btn primary small", onclick: () => run(confirmBtn, () => send("Confirmed"), "Phishing label confirmed.", load) }, "Confirm");
    const dismissBtn = el("button", { type: "button", class: "btn small", onclick: () => run(dismissBtn, () => send("Dismissed"), "Phishing label dismissed.", load) }, "Dismiss");
    box.append(el("div", { class: "btn-row" }, confirmBtn, dismissBtn));
    return box;
  }

  // Tabbed Activity Hub (Notes | Response Checklist | Audit History)
  function activityHub(inc, users, canWork) {
    const notesPane = el("div");
    const checkPane = el("div", { hidden: true });
    const histPane = el("div", { hidden: true });

    const tabNotes = el("button", { type: "button", class: "tab-btn active", onclick: () => switchTab("notes") }, icon("messageSquare", 14), "Notes");
    const tabCheck = el("button", { type: "button", class: "tab-btn", onclick: () => switchTab("check") }, icon("clipboardCheck", 14), "Checklist");
    const tabHist = el("button", { type: "button", class: "tab-btn", onclick: () => switchTab("hist") }, icon("history", 14), "Audit history");

    function switchTab(name) {
      tabNotes.classList.toggle("active", name === "notes");
      tabCheck.classList.toggle("active", name === "check");
      tabHist.classList.toggle("active", name === "hist");
      notesPane.hidden = name !== "notes";
      checkPane.hidden = name !== "check";
      histPane.hidden = name !== "hist";
    }

    loadNotesInto(notesPane, inc, users, canWork);
    loadChecklistInto(checkPane, inc, users, canWork);
    loadHistoryInto(histPane, inc, users);

    return el("section", { class: "card" },
      el("div", { class: "card-header" },
        el("h2", null, "Activity & documentation"),
        el("div", { class: "tabs", role: "tablist" }, tabNotes, tabCheck, tabHist)),
      notesPane,
      checkPane,
      histPane);
  }

  async function loadNotesInto(pane, inc, users, canAdd) {
    pane.replaceChildren(loadingState("Loading notes..."));
    const url = "/api/incidents/" + inc.incident_id + "/notes";
    try {
      const notes = list(await api("GET", url));
      pane.replaceChildren();
      if (notes.length === 0) {
        pane.append(emptyState({ iconName: "messageSquare", title: "No investigation notes yet", text: "Notes form a permanent timeline of actions taken during investigation." }));
      } else {
        pane.append(el("ul", { class: "timeline" }, notes.map((n) => {
          const authorName = nameOf(users, n.author_id);
          return el("li", null,
            avatar(authorName),
            el("div", { class: "timeline-content" },
              el("div", { class: "meta" }, el("strong", { style: "color:var(--text)" }, authorName), timeTag(n.created_at)),
              el("div", { class: "text" }, n.note_text)));
        })));
      }
      if (canAdd) {
        const text = textarea("", "Add an investigation note (permanent once saved)...");
        const btn = el("button", {
          type: "button",
          class: "btn primary small",
          onclick: () => {
            if (!text.value.trim()) { toast("Write a note first.", "error"); return; }
            run(btn, () => edit(inc, "POST", url, { note_text: text.value.trim() }), "Note added.", () => loadNotesInto(pane, inc, users, canAdd));
          }
        }, icon("plus", 14), "Add note");
        pane.append(el("div", { style: (notes.length === 0 ? "margin-top:1rem;" : "") + "padding-top:1rem;border-top:1px solid var(--border)" },
          field("New note", text),
          el("div", { class: "btn-row" }, btn)));
      }
    } catch (err) {
      pane.replaceChildren();
      showError(pane, err);
    }
  }

  async function loadChecklistInto(pane, inc, users, canTick) {
    pane.replaceChildren(loadingState("Loading checklist..."));
    try {
      const data = await api("GET", "/api/incidents/" + inc.incident_id + "/checklist");
      pane.replaceChildren();
      const items = list(data);
      const doneCount = data.completed !== undefined ? data.completed : items.filter((i) => i.is_done).length;
      const totalCount = data.total !== undefined ? data.total : items.length;
      if (items.length === 0) {
        pane.append(emptyState({ iconName: "clipboardCheck", title: "No checklist generated yet", text: "A guided response checklist for " + inc.type + " is created automatically when a responder is assigned." }));
        return;
      }
      const pct = totalCount > 0 ? Math.round((doneCount / totalCount) * 100) : 0;
      pane.append(
        el("div", { style: "display:flex;justify-content:space-between;font-size:.84rem;font-weight:500" },
          el("span", null, doneCount + " of " + totalCount + " steps completed"),
          el("span", { class: "muted" }, pct + "%")),
        el("div", { class: "progress" }, el("div", { style: "width:" + pct + "%" })));

      const ul = el("ul", { class: "checklist" });
      for (const item of items) {
        const box = el("input", {
          type: "checkbox",
          checked: item.is_done,
          disabled: !canTick,
          onchange: async (e) => {
            const wanted = e.target.checked;
            try {
              await edit(inc, "PATCH", "/api/incidents/" + inc.incident_id + "/checklist/" + item.item_id, { is_done: wanted });
              await loadChecklistInto(pane, inc, users, canTick);
            } catch (err) {
              e.target.checked = !wanted;
              toast(err.message, "error");
            }
          }
        });
        const meta = item.is_done
          ? el("span", { class: "meta" }, "Completed by " + nameOf(users, item.done_by) + " · " + fmtDateTime(item.done_at))
          : null;
        ul.append(el("li", null, el("label", null, box, el("span", { class: item.is_done ? "done-text" : "" }, item.step_text)), meta));
      }
      pane.append(ul);
      if (!canTick) pane.append(el("p", { class: "muted small-text", style: "margin-top:.75rem" }, "Only the assigned responder or an Administrator can tick steps."));
    } catch (err) {
      pane.replaceChildren();
      showError(pane, err);
    }
  }

  async function loadHistoryInto(pane, inc, users) {
    pane.replaceChildren(loadingState("Loading audit history..."));
    try {
      const rows = list(await api("GET", "/api/incidents/" + inc.incident_id + "/history"));
      pane.replaceChildren();
      if (rows.length === 0) {
        pane.append(emptyState({ iconName: "history", title: "No changes recorded yet", text: "Every status transition, assignment, and review is logged here permanently." }));
        return;
      }
      pane.append(el("div", { class: "table-wrap" }, el("table", null,
        el("thead", null, el("tr", null, el("th", null, "When"), el("th", null, "Actor"), el("th", null, "Field"), el("th", null, "Before"), el("th", null, "After"))),
        el("tbody", null, rows.map((r) => el("tr", null,
          el("td", { style: "white-space:nowrap" }, timeTag(r.changed_at)),
          el("td", null, r.changed_by === null || r.changed_by === undefined ? badge("System") : userChip(nameOf(users, r.changed_by))),
          el("td", { style: "font-weight:500" }, r.field_changed),
          el("td", { class: "muted" }, r.old_value === null || r.old_value === undefined ? "—" : r.old_value),
          el("td", null, r.new_value === null || r.new_value === undefined ? "—" : r.new_value)))))));
    } catch (err) {
      pane.replaceChildren();
      showError(pane, err);
    }
  }

  await load();
}
