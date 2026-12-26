using System;
using System.Linq;
using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;

namespace CyLog.Services
{
    // FR-013: Closure review (Administrator approves closure or returns incident to Investigating).
    // Enforces BR-3, BR-9, and BR-11.
    public class ClosureService
    {
        private readonly AppDbContext _db;
        private readonly NotificationService _notifications;
        private readonly IncidentHistoryService _history;
        private readonly ChecklistService _checklist;

        // Outcomes that require reporter confirmation (or 3 days elapsed) before closure (BR-11).
        private static readonly string[] ConfirmationRequiredOutcomes = { "Fixed", "Mitigated", "Escalated" };

        public ClosureService(AppDbContext db, IncidentHistoryService history, NotificationService notifications, ChecklistService? checklist = null)
        {
            _db = db;
            _notifications = notifications;
            _history = history;
            _checklist = checklist ?? new ChecklistService(db, history, notifications);
        }

        // POST /api/incidents/{id}/closure-review
        public ClosureReviewResponse ReviewClosure(int incidentId, ClosureReviewRequest? request, User? currentUser)
        {
            // Must be logged in.
            if (currentUser == null)
            {
                throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "You must be logged in.");
            }

            // BR-9: Only an Administrator can close or review closure of an incident.
            if (currentUser.Role != "Administrator")
            {
                throw new IncidentLifecycleException(403, "FORBIDDEN", "Only an Administrator can close an incident.");
            }

            Incident? incident = _db.Incidents.FirstOrDefault(i => i.IncidentId == incidentId);
            if (incident == null)
            {
                throw new IncidentLifecycleException(404, "NOT_FOUND", "Incident not found.");
            }

            if (incident.Status == "Closed")
                throw new IncidentLifecycleException(403, "FORBIDDEN", "Closed incidents are read-only.");

            // Closure review applies only to Resolved incidents.
            if (incident.Status != "Resolved")
            {
                throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "Only a Resolved incident can go through closure review.", "status");
            }

            string decision = (request?.Decision ?? "").Trim().ToLowerInvariant();
            if (decision != "approve" && decision != "return")
            {
                throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "Decision must be approve or return.", "decision");
            }

            if (decision == "return")
            {
                return ReturnToInvestigating(incident, request?.Reason, currentUser);
            }

            return ApproveClosure(incident, request?.ClosureNote, currentUser);
        }

        // Handles decision == "approve" (BR-9 and BR-11).
        private ClosureReviewResponse ApproveClosure(Incident incident, string? closureNote, User currentUser)
        {
            // Reassignment after resolution must not bypass independent review or restart the clock.
            var resolution = _db.IncidentHistories
                .Where(h => h.IncidentId == incident.IncidentId && h.FieldChanged == "status" && h.NewValue == "Resolved")
                .OrderByDescending(h => h.HistoryId)
                .FirstOrDefault();
            bool markNoResponse = false;

            // BR-11: Check reporter confirmation for Fixed, Mitigated, and Escalated outcomes.
            bool needsConfirmation = incident.ResolutionOutcome != null &&
                ConfirmationRequiredOutcomes.Contains(incident.ResolutionOutcome);

            if (needsConfirmation)
            {
                bool reporterConfirmed = string.Equals(incident.ReporterFeedback, "Fixed", StringComparison.OrdinalIgnoreCase);

                if (!reporterConfirmed)
                {
                    // Check if 3 days have passed with no answer OR reporter account was deactivated (FSD Section 8).
                    User? reporter = _db.Users.FirstOrDefault(u => u.UserId == incident.ReportedBy);
                    bool reporterDeactivated = reporter == null || !reporter.IsActive;
                    bool threeDaysPassed = (DateTime.UtcNow - (resolution?.ChangedAt ?? incident.UpdatedAt)).TotalDays >= 3;

                    if (threeDaysPassed || reporterDeactivated)
                    {
                        markNoResponse = true;
                    }
                    else
                    {
                        throw new IncidentLifecycleException(
                            400,
                            "VALIDATION_ERROR",
                            "Waiting for the reporter to confirm the fix, or for 3 days to pass.",
                            "reporter_feedback"
                        );
                    }
                }
            }

            // BR-9: Check self-closure rule (Admin should not close an incident they resolved themselves).
            bool isSelfClosed = (resolution?.ChangedBy ?? incident.AssignedTo) == currentUser.UserId;
            if (isSelfClosed)
            {
                int activeAdminCount = _db.Users.Count(u => u.Role == "Administrator" && u.IsActive);
                if (activeAdminCount > 1)
                {
                    throw new IncidentLifecycleException(
                        403,
                        "FORBIDDEN",
                        "Another Administrator must review and close an incident you resolved."
                    );
                }

                // Single-Administrator exception: allowed only with a closure note.
                if (string.IsNullOrWhiteSpace(closureNote))
                {
                    throw new IncidentLifecycleException(
                        400,
                        "VALIDATION_ERROR",
                        "Enter a closure note when self-closing an incident.",
                        "closure_note"
                    );
                }
            }

            if (markNoResponse)
            {
                _history.RecordHistory(incident.IncidentId, currentUser.UserId, "reporter_feedback", incident.ReporterFeedback, "No response");
                incident.ReporterFeedback = "No response";
            }
            _notifications.NotifyUser(incident.ReportedBy, incident.IncidentId, $"Incident #{incident.IncidentId} was closed.");

            // Update incident to Closed and record closure metadata.
            incident.Status = "Closed";
            incident.ClosedBy = currentUser.UserId;
            incident.ClosedAt = DateTime.UtcNow;
            if (!string.IsNullOrWhiteSpace(closureNote))
            {
                _history.RecordHistory(incident.IncidentId, currentUser.UserId, "closure_note", incident.ClosureNote, closureNote.Trim());
                incident.ClosureNote = closureNote.Trim();
            }

            // Record immutable audit history entries (FR-007 & BR-9).
            _history.RecordHistory(incident.IncidentId, currentUser.UserId, "status", "Resolved", "Closed");
            _history.RecordHistory(incident.IncidentId, currentUser.UserId, "closed_by", null, currentUser.UserId.ToString());
            if (isSelfClosed)
            {
                _history.RecordHistory(incident.IncidentId, currentUser.UserId, "self_closed", null, "true");
            }

            _db.SaveChanges();

            return new ClosureReviewResponse
            {
                IncidentId = incident.IncidentId,
                Status = incident.Status,
                ClosedBy = incident.ClosedBy,
                SelfClosed = isSelfClosed,
                Checklist = _checklist.GetChecklistSummary(incident.IncidentId)
            };
        }

        // Handles decision == "return" (BR-3: reason is required, moves back to Investigating).
        private ClosureReviewResponse ReturnToInvestigating(Incident incident, string? reason, User currentUser)
        {
            if (string.IsNullOrWhiteSpace(reason))
            {
                throw new IncidentLifecycleException(
                    400,
                    "VALIDATION_ERROR",
                    "Enter a reason for returning the incident.",
                    "reason"
                );
            }

            incident.Status = "Investigating";

            // Record status change and return reason in audit history (FR-007).
            _history.RecordHistory(incident.IncidentId, currentUser.UserId, "status", "Resolved", "Investigating");
            if (incident.AssignedTo.HasValue)
                _notifications.NotifyUser(incident.AssignedTo.Value, incident.IncidentId, $"Incident #{incident.IncidentId} was returned to Investigating.");
            _history.RecordHistory(incident.IncidentId, currentUser.UserId, "return_reason", null, reason.Trim());

            _db.SaveChanges();

            return new ClosureReviewResponse
            {
                IncidentId = incident.IncidentId,
                Status = incident.Status,
                Checklist = _checklist.GetChecklistSummary(incident.IncidentId)
            };
        }
    }
}
