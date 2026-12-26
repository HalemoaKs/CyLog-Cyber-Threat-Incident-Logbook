using System;
using System.Linq;
using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;

namespace CyLog.Services
{
    // FR-014: Reporter fix confirmation (POST /api/incidents/{id}/feedback).
    // Enforces BR-5, BR-11, and UC8 rules in the service layer.
    public class ReporterFeedbackService
    {
        private readonly AppDbContext _db;
        private readonly IncidentHistoryService _history;

        // Outcomes where the reporter must confirm Fixed (or 3 days pass) before closure (BR-11).
        private static readonly string[] ConfirmationRequiredOutcomes = { "Fixed", "Mitigated", "Escalated" };

        // Outcomes where the reporter is informed and may comment, but confirmation is not required (BR-11).
        private static readonly string[] InformationalOutcomes = { "False Alarm", "Duplicate", "Accepted Risk" };

        private readonly NotificationService _notifications;

        public ReporterFeedbackService(AppDbContext db, IncidentHistoryService history, NotificationService notifications)
        {
            _db = db;
            _history = history;
            _notifications = notifications;
        }

        // POST /api/incidents/{id}/feedback (original submitter only)
        public ReporterFeedbackResponse SubmitFeedback(int incidentId, ReporterFeedbackRequest? request, User? currentUser)
        {
            // Must be logged in.
            if (currentUser == null)
            {
                throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "You must be logged in.");
            }

            if (!currentUser.IsActive)
            {
                throw new IncidentLifecycleException(403, "FORBIDDEN", "Your account has been deactivated.");
            }

            // Any supported role may submit a report. Feedback belongs to its original author.
            if (currentUser.Role is not ("Reporter" or "IT Staff" or "Administrator"))
            {
                throw new IncidentLifecycleException(403, "FORBIDDEN", "Only the reporter who submitted this incident can submit feedback.");
            }

            Incident? incident = _db.Incidents.FirstOrDefault(i => i.IncidentId == incidentId);
            if (incident == null)
            {
                throw new IncidentLifecycleException(404, "NOT_FOUND", "Incident not found.");
            }

            // Reporter can only give feedback on incidents they reported.
            if (incident.ReportedBy != currentUser.UserId)
            {
                throw new IncidentLifecycleException(403, "FORBIDDEN", "You can only submit feedback for incidents you reported.");
            }

            // BR-5: Closed incidents are read-only.
            if (incident.Status == "Closed")
            {
                throw new IncidentLifecycleException(403, "FORBIDDEN", "Closed incidents are read-only.");
            }

            // UC8 pre-condition: incident must be Resolved before reporter feedback is submitted.
            if (incident.Status != "Resolved")
            {
                throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "Feedback can only be submitted when the incident is Resolved.", "status");
            }

            string rawAnswer = (request?.Answer ?? "").Trim();
            string comment = (request?.Comment ?? "").Trim();
            bool isInformational = IsInformationalOutcome(incident.ResolutionOutcome);

            string? cleanAnswer = null;
            if (rawAnswer != "")
            {
                cleanAnswer = NormalizeAnswer(rawAnswer);
                if (cleanAnswer == null)
                {
                    throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "Answer must be Fixed or Not fixed.", "answer");
                }
            }
            else if (isInformational && comment != "")
            {
                // BR-11: For False Alarm, Duplicate and Accepted Risk, reporter may comment without confirming.
                cleanAnswer = null;
            }
            else if (isInformational)
            {
                throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "Please provide an answer (Fixed or Not fixed) or a comment.", "answer");
            }
            else
            {
                throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "Please answer whether the problem is Fixed or Not fixed.", "answer");
            }

            // Save optional reporter comment to incident_notes (BR-11).
            if (comment != "")
            {
                IncidentNote note = new IncidentNote
                {
                    IncidentId = incident.IncidentId,
                    AuthorId = currentUser.UserId,
                    NoteText = comment,
                    CreatedAt = DateTime.UtcNow
                };
                _db.IncidentNotes.Add(note);
                if (cleanAnswer == null)
                    _history.RecordHistory(incidentId, currentUser.UserId, "reporter_comment", null, "Added");
            }

            bool returnedToInvestigating = false;

            if (cleanAnswer == "Fixed")
            {
                string? oldFeedback = incident.ReporterFeedback;
                incident.ReporterFeedback = "Fixed";
                _history.RecordHistory(incident.IncidentId, currentUser.UserId, "reporter_feedback", oldFeedback, "Fixed");
            }
            else if (cleanAnswer == "Not fixed")
            {
                string? oldFeedback = incident.ReporterFeedback;
                string oldStatus = incident.Status;

                incident.ReporterFeedback = "Not fixed";
                incident.Status = "Investigating";
                returnedToInvestigating = true;

                // Record reporter's feedback change (by reporter) and automatic return.
                _history.RecordHistory(incident.IncidentId, currentUser.UserId, "reporter_feedback", oldFeedback, "Not fixed");
                _history.RecordHistory(incident.IncidentId, currentUser.UserId, "status", oldStatus, "Investigating");
            }
            else
            {
                // Comment-only on False Alarm, Duplicate, or Accepted Risk: keep status Resolved.
                if (string.IsNullOrWhiteSpace(incident.ReporterFeedback))
                {
                    incident.ReporterFeedback = "Not asked";
                }
            }

            // BR-11: Notify the assigned responder when the incident is automatically returned to Investigating.
            if (returnedToInvestigating && incident.AssignedTo.HasValue)
            {
                string message = comment != ""
                    ? "Reporter marked incident #" + incident.IncidentId + " as Not fixed (returned to Investigating): " + comment
                    : "Reporter marked incident #" + incident.IncidentId + " as Not fixed. Incident returned to Investigating.";

                _notifications.NotifyUser(incident.AssignedTo.Value, incident.IncidentId, message);
            }

            else if (cleanAnswer == "Fixed")
            {
                _notifications.NotifyAdministrators(incidentId, $"Reporter confirmed incident #{incidentId} is fixed.");
            }
            else if (comment != "" && incident.AssignedTo.HasValue)
            {
                _notifications.NotifyUser(incident.AssignedTo.Value, incidentId, $"Reporter commented on incident #{incidentId}.");
            }

            _db.SaveChanges();
            return new ReporterFeedbackResponse
            {
                IncidentId = incident.IncidentId,
                ReporterFeedback = incident.ReporterFeedback ?? "Not asked"
            };
        }

        // Helper for checking whether BR-11 requires reporter confirmation for a resolution outcome.
        public static bool RequiresConfirmation(string? resolutionOutcome)
        {
            if (string.IsNullOrWhiteSpace(resolutionOutcome))
            {
                return false;
            }

            string trimmed = resolutionOutcome.Trim();
            return ConfirmationRequiredOutcomes.Any(o => o.Equals(trimmed, StringComparison.OrdinalIgnoreCase));
        }

        // Helper for checking whether an outcome is informational-only under BR-11.
        public static bool IsInformationalOutcome(string? resolutionOutcome)
        {
            if (string.IsNullOrWhiteSpace(resolutionOutcome))
            {
                return false;
            }

            string trimmed = resolutionOutcome.Trim();
            return InformationalOutcomes.Any(o => o.Equals(trimmed, StringComparison.OrdinalIgnoreCase));
        }

        private static string? NormalizeAnswer(string rawAnswer)
        {
            if (rawAnswer.Equals("Fixed", StringComparison.OrdinalIgnoreCase))
            {
                return "Fixed";
            }
            else if (rawAnswer.Equals("Not fixed", StringComparison.OrdinalIgnoreCase))
            {
                return "Not fixed";
            }

            return null;
        }
    }
}
