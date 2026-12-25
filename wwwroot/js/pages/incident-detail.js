import { api, list, loadUsers, nameOf, isStaff } from "../api.js";
import { el, clear, field, select, card, badge, sevBadge, statusBadge, fmtDateTime, showError, toast, run, OUTCOMES } from "../ui.js";

// [key, label, kind]  kind: user | time | incident
const DETAIL_FIELDS = [
  ["incident_date", "Incident date"],
  ["type", "Type"],
  ["reported_by", "Reported by", "user"],
  ["assigned_to", "Assigned to", "user"],
  ["phishing_label", "Phishing label"],
  ["phishing_review", "Label review"],
  ["resolution_outcome", "Resolution outcome"],
  ["resolution_summary", "What happened"],
  ["action_taken", "Action taken"],
  ["root_cause", "Root cause"],
  ["escalated_to", "Escalated to"],
  ["duplicate_of", "Duplicate of", "incident"],
  ["reporter_feedback", "Reporter feedback"],
  ["closed_by", "Closed by", "user"],
  ["closure_note", "Closure note"],
  ["respond_by", "Respond by", "time"],
  ["created_at", "Created", "time"],
  ["updated_at", "Last updated", "time"],
  ["closed_at", "Closed at", "time"]
];

function textarea(value, placeholder) {
  return el("textarea", { placeholder: placeholder || "" }, value || "");
}

export async function incidentDetailPage(root, ctx) {
  const id = Number(ctx.params[0]);
  const me = ctx.me;
  const holder = el("div");
  root.append(el("p", null, el("a", { href: "/incidents" }, "< Back to incidents")), holder);

  async function load() {
    clear(holder);
    holder.append(el("p", { class: "loading" }, "Loading..."));

    let inc;
    let users;
    try {
      [inc, users] = await Promise.all([
        api("GET", "/api/incidents/" + id),
        isStaff(me.role) ? loadUsers() : Promise.resolve([])
      ]);
    } catch (err) {
      clear(holder);
      showError(holder, err);
      return;
    }
    clear(holder);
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

    // ----- header -----
    holder.append(el("div", { class: "header-row" },
      el("h1", null, "Incident #" + inc.incident_id),
      sevBadge(inc.severity),
      statusBadge(inc.status),
      inc.phishing_label && inc.phishing_label !== "None" ? badge(inc.phishing_label, "b-phish") : null,
      overdue ? badge("Overdue", "b-overdue") : null));

    // ----- details -----
    const dl = el("dl", { class: "details" });
    dl.append(el("dt", null, "Description"), el("dd", null, inc.description));
    for (const [key, label, kind] of DETAIL_FIELDS) {
      const value = inc[key];
      if (value === null || value === undefined || value === "") continue;
      let shown = value;
      if (kind === "user") shown = nameOf(users, value);
      else if (kind === "time") shown = fmtDateTime(value);
      else if (kind === "incident") shown = el("a", { href: "/incidents/" + value }, "#" + value);
      dl.append(el("dt", null, label), el("dd", null, shown));
    }
    holder.append(card("Details", dl));

    if (closed) holder.append(el("div", { class: "alert info" }, "Closed incidents are read-only."));

    // ----- actions by role -----
    if (staff && !closed) holder.append(assignmentCard(inc, users));
    if (staff && !closed) holder.append(statusCard(inc, canWork));
    if (staff && canWork && inc.status === "Investigating") holder.append(resolutionCard(inc));
    if (admin && inc.status === "Resolved") holder.append(closureCard(inc));
    if (own && inc.status === "Resolved") holder.append(feedbackCard(inc));
    if (staff && inc.phishing_label === "Possible Phishing") holder.append(phishingCard(inc, closed));

    // ----- timeline cards (staff only; the server refuses Reporters) -----
    if (staff) {
      holder.append(checklistCard(inc, users, canWork));
      holder.append(notesCard(inc, users, canWork));
      holder.append(historyCard(inc, users));
    }
  }

  // FR-004: PUT /api/incidents/{id}/assignment
  function assignmentCard(inc, users) {
    const responders = users.filter((u) => (u.role === "IT Staff" || u.role === "Administrator") && u.is_active !== false);
    const control = responders.length > 0
      ? select(responders.map((u) => ({ value: u.user_id, label: u.full_name + " (" + u.role + ")" })), { placeholder: "Choose a responder", value: inc.assigned_to })
      : el("input", { type: "number", min: "1", placeholder: "Responder user ID", value: inc.assigned_to });
    const btn = el("button", { class: "btn primary", onclick: () => {
      if (!control.value) {
        toast("Choose a responder first.", "error");
        return;
      }
      run(btn, () => api("PUT", "/api/incidents/" + inc.incident_id + "/assignment", { assigned_to: Number(control.value) }), "Responder saved.", load);
    } }, "Save assignment");
    return card("Assignment", el("div", { class: "inline" }, control, btn));
  }

  // FR-005: PATCH /api/incidents/{id}/status
  function statusCard(inc, canWork) {
    const box = card("Status");
    if (!canWork) {
      box.append(el("p", { class: "muted" }, "Only the assigned responder or an Administrator can change the status."));
      return box;
    }
    if (inc.status === "Open") {
      if (inc.assigned_to === null || inc.assigned_to === undefined) {
        box.append(el("p", { class: "muted" }, "Assign a responder before changing the status."));
      } else {
        const btn = el("button", { class: "btn primary", onclick: () => run(btn,
          () => api("PATCH", "/api/incidents/" + inc.incident_id + "/status", { status: "Investigating" }),
          "Status is now Investigating.", load) }, "Start investigating");
        box.append(btn);
      }
    } else if (inc.status === "Investigating") {
      box.append(el("p", { class: "muted" }, "Fill in the resolution below to mark this incident Resolved."));
    } else if (inc.status === "Resolved") {
      // BR-3: back to Investigating needs a reason
      const reason = el("input", { type: "text", placeholder: "Reason (required)" });
      const btn = el("button", { class: "btn", onclick: () => {
        if (!reason.value.trim()) {
          toast("Enter a reason for returning the incident.", "error");
          return;
        }
        run(btn, () => api("PATCH", "/api/incidents/" + inc.incident_id + "/status", { status: "Investigating", reason: reason.value.trim() }),
          "Returned to Investigating.", load);
      } }, "Return to Investigating");
      box.append(el("p", { class: "muted" }, "The problem came back? Return it to Investigating with a reason."), el("div", { class: "inline" }, reason, btn));
    }
    return box;
  }

  // FR-006: PUT /api/incidents/{id}/resolution, then PATCH status Resolved
  function resolutionCard(inc) {
    const outcome = select(OUTCOMES, { placeholder: "Choose an outcome", value: inc.resolution_outcome });
    const summary = textarea(inc.resolution_summary, "What happened");
    const action = textarea(inc.action_taken, "Action taken");
    const cause = textarea(inc.root_cause, "Root cause");
    const escalated = el("input", { type: "text", value: inc.escalated_to });
    const duplicate = el("input", { type: "number", min: "1", value: inc.duplicate_of });
    const escalatedField = field("Escalated to", escalated, "Who it was handed to (vendor, internet provider, authority)");
    const duplicateField = field("Duplicate of incident ID", duplicate);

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
    const saveBtn = el("button", { class: "btn", onclick: () => run(saveBtn,
      () => api("PUT", url + "/resolution", payload(false)), "Resolution saved.", load) }, "Save resolution only");
    const resolveBtn = el("button", { class: "btn primary", onclick: () => run(resolveBtn, async () => {
      await api("PUT", url + "/resolution", payload(true));
      await api("PATCH", url + "/status", { status: "Resolved" });
    }, "Marked Resolved. It now waits for closure review.", load) }, "Save and mark Resolved");

    return card("Resolution",
      field("Outcome", outcome),
      field("What happened", summary),
      field("Action taken", action),
      field("Root cause", cause),
      escalatedField,
      duplicateField,
      el("div", { class: "btn-row" }, saveBtn, resolveBtn));
  }

  // FR-013: POST /api/incidents/{id}/closure-review
  function closureCard(inc) {
    const url = "/api/incidents/" + inc.incident_id + "/closure-review";
    const note = textarea("", "Closure note (needed if you closed your own incident)");
    const reason = el("input", { type: "text", placeholder: "Reason for returning (required)" });
    const approve = el("button", { class: "btn primary", onclick: () => run(approve,
      () => api("POST", url, { decision: "approve", closure_note: note.value.trim() }), "Incident closed.", load) }, "Approve and close");
    const back = el("button", { class: "btn danger", onclick: () => {
      if (!reason.value.trim()) {
        toast("Enter a reason for returning the incident.", "error");
        return;
      }
      run(back, () => api("POST", url, { decision: "return", reason: reason.value.trim() }), "Returned to Investigating.", load);
    } }, "Return to Investigating");

    return card("Closure review",
      el("p", { class: "muted" }, "Reporter feedback: " + (inc.reporter_feedback || "Not asked") + ". Fixed, Mitigated and Escalated need the reporter to confirm (or 3 days without an answer)."),
      field("Closure note", note),
      el("div", { class: "btn-row" }, approve),
      el("h3", null, "Or send it back"),
      el("div", { class: "inline" }, reason, back));
  }

  // FR-014: POST /api/incidents/{id}/feedback
  function feedbackCard(inc) {
    const answered = inc.reporter_feedback === "Fixed" || inc.reporter_feedback === "Not fixed";
    if (answered) {
      return card("Is the problem fixed?", el("p", null, "You answered: " + inc.reporter_feedback + "."));
    }
    const comment = textarea("", "Comment (optional)");
    const radios = ["Fixed", "Not fixed"].map((value) => el("label", null, el("input", { type: "radio", name: "answer", value: value }), value));
    const btn = el("button", { class: "btn primary", onclick: () => {
      const picked = radios.map((r) => r.querySelector("input")).find((i) => i.checked);
      if (!picked) {
        toast("Choose Fixed or Not fixed.", "error");
        return;
      }
      run(btn, () => api("POST", "/api/incidents/" + inc.incident_id + "/feedback", { answer: picked.value, comment: comment.value.trim() }),
        "Thank you for your answer.", load);
    } }, "Send answer");
    return card("Is the problem fixed?",
      el("p", { class: "muted" }, "IT marked this Resolved. Please tell us if the problem is gone."),
      el("div", { class: "radio-row" }, radios),
      field("Comment", comment),
      el("div", { class: "btn-row" }, btn));
  }

  // FR-015: PATCH /api/incidents/{id}/phishing-review
  function phishingCard(inc, closed) {
    const box = card("Possible Phishing label",
      el("p", null, "Review status: ", inc.phishing_review || "Unreviewed"),
      el("p", { class: "muted small-text" }, "The ticket and its history are not affected by this review."));
    if (closed) return box;
    const send = (review) => api("PATCH", "/api/incidents/" + inc.incident_id + "/phishing-review", { review: review });
    const confirmBtn = el("button", { class: "btn primary", onclick: () => run(confirmBtn, () => send("Confirmed"), "Label confirmed.", load) }, "Confirm label");
    const dismissBtn = el("button", { class: "btn", onclick: () => run(dismissBtn, () => send("Dismissed"), "Label dismissed.", load) }, "Dismiss label");
    box.append(el("div", { class: "btn-row" }, confirmBtn, dismissBtn));
    return box;
  }

  // FR-017: GET + PATCH /api/incidents/{id}/checklist
  function checklistCard(inc, users, canTick) {
    const body = el("div", null, el("p", { class: "loading" }, "Loading..."));
    const box = card("Response checklist", body);

    async function loadChecklist() {
      try {
        const data = await api("GET", "/api/incidents/" + inc.incident_id + "/checklist");
        clear(body);
        const items = list(data);
        const progress = {
          done: data.completed !== undefined ? data.completed : items.filter((i) => i.is_done).length,
          total: data.total !== undefined ? data.total : items.length
        };
        if (items.length === 0) {
          body.append(el("p", { class: "muted" }, "The checklist is created when a responder is assigned."));
          return;
        }
        const pct = progress.total > 0 ? Math.round((progress.done / progress.total) * 100) : 0;
        body.append(el("p", null, progress.done + " of " + progress.total + " steps done"),
          el("div", { class: "progress" }, el("div", { style: "width:" + pct + "%" })));

        const ul = el("ul", { class: "checklist" });
        for (const item of items) {
          const box2 = el("input", { type: "checkbox", checked: item.is_done, disabled: !canTick, onchange: async (e) => {
            const wanted = e.target.checked;
            try {
              await api("PATCH", "/api/incidents/" + inc.incident_id + "/checklist/" + item.item_id, { is_done: wanted });
              await loadChecklist();
            } catch (err) {
              e.target.checked = !wanted;
              toast(err.message, "error");
            }
          } });
          const meta = item.is_done
            ? el("span", { class: "meta" }, "Done by " + nameOf(users, item.done_by) + " on " + fmtDateTime(item.done_at))
            : null;
          ul.append(el("li", null, el("label", null, box2, el("span", { class: item.is_done ? "done-text" : "" }, item.step_text)), meta));
        }
        body.append(ul);
        if (!canTick) body.append(el("p", { class: "muted small-text" }, "Only the assigned responder or an Administrator can tick steps."));
      } catch (err) {
        clear(body);
        showError(body, err);
      }
    }
    loadChecklist();
    return box;
  }

  // FR-016: GET + POST /api/incidents/{id}/notes
  function notesCard(inc, users, canAdd) {
    const body = el("div", null, el("p", { class: "loading" }, "Loading..."));
    const box = card("Investigation notes", body);
    const url = "/api/incidents/" + inc.incident_id + "/notes";

    async function loadNotes() {
      clear(body);
      try {
        const notes = list(await api("GET", url));
        if (notes.length === 0) body.append(el("p", { class: "muted" }, "No notes yet."));
        else {
          body.append(el("ul", { class: "timeline" }, notes.map((n) => el("li", null,
            el("div", { class: "meta" }, nameOf(users, n.author_id) + " - " + fmtDateTime(n.created_at)),
            el("div", { class: "text" }, n.note_text)))));
        }
      } catch (err) {
        showError(body, err);
        return;
      }

      if (canAdd) {
        const text = textarea("", "Write a note. Notes cannot be edited after saving.");
        const btn = el("button", { class: "btn primary", onclick: () => {
          if (!text.value.trim()) {
            toast("Write a note first.", "error");
            return;
          }
          run(btn, () => api("POST", url, { note_text: text.value.trim() }), "Note added.", loadNotes);
        } }, "Add note");
        body.append(field("New note", text), el("div", { class: "btn-row" }, btn));
      }
    }
    loadNotes();
    return box;
  }

  // FR-007: GET /api/incidents/{id}/history
  function historyCard(inc, users) {
    const body = el("div", null, el("p", { class: "loading" }, "Loading..."));
    const box = card("Change history", body);
    api("GET", "/api/incidents/" + inc.incident_id + "/history").then((data) => {
      clear(body);
      const rows = list(data);
      if (rows.length === 0) {
        body.append(el("p", { class: "muted" }, "No changes recorded yet."));
        return;
      }
      body.append(el("div", { class: "table-wrap" }, el("table", null,
        el("thead", null, el("tr", null, el("th", null, "When"), el("th", null, "Who"), el("th", null, "Field"), el("th", null, "From"), el("th", null, "To"))),
        el("tbody", null, rows.map((r) => el("tr", null,
          el("td", null, fmtDateTime(r.changed_at)),
          el("td", null, r.changed_by === null || r.changed_by === undefined ? "System" : nameOf(users, r.changed_by)),
          el("td", null, r.field_changed),
          el("td", null, r.old_value === null || r.old_value === undefined ? "-" : r.old_value),
          el("td", null, r.new_value === null || r.new_value === undefined ? "-" : r.new_value)))))));
    }).catch((err) => {
      clear(body);
      showError(body, err);
    });
    return box;
  }

  await load();
}
