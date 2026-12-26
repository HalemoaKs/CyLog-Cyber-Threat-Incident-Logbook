using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;
using System.Globalization;

namespace CyLog.Services
{
    // simple exception so the controller knows which HTTP status and error code to send back
    public class IncidentLifecycleException : Exception
    {
        public int StatusCode { get; }
        public string Code { get; }
        public string? Field { get; }

        public IncidentLifecycleException(int statusCode, string code, string message, string? field = null)
            : base(message)
        {
            StatusCode = statusCode;
            Code = code;
            Field = field;
        }
    }

    // FR-004 (assign responder), FR-005 (status lifecycle), FR-006 (resolution)
    // all the business rules are in here so other views/APIs use the same checks
    public class IncidentLifecycleService
    {
        private readonly AppDbContext _db;
        private readonly IncidentHistoryService _history;
        private readonly NotificationService _notifications;
        private readonly ChecklistService _checklist;

        // the normal flow, one step at a time (Closed is not in here on purpose)
        private static readonly string[] StatusFlow = { "Open", "Investigating", "Resolved" };
        private static readonly string[] AllStatuses = { "Open", "Investigating", "Resolved", "Closed" };
        private static readonly string[] ResolutionOutcomes = { "Fixed", "Mitigated", "Escalated", "Accepted Risk", "False Alarm", "Duplicate" };

        public IncidentLifecycleService(
            AppDbContext db,
            IncidentHistoryService history,
            NotificationService notifications,
            ChecklistService? checklist = null)
        {
            _db = db;
            _history = history;
            _notifications = notifications;
            _checklist = checklist ?? new ChecklistService(db, history, notifications);
        }

        // =====================================================
        // FR-004: Responder Assignment
        // =====================================================
        public AssignmentResponse AssignResponder(int incidentId, AssignmentRequest? request, User? currentUser)
        {
            // must be logged in
            if (currentUser == null)
            {
                throw Unauthenticated();
            }

            // only IT Staff and Administrator can assign
            if (currentUser.Role != "IT Staff" && currentUser.Role != "Administrator")
            {
                throw Forbidden("Only IT Staff or an Administrator can assign a responder.");
            }

            Incident? incident = _db.Incidents.FirstOrDefault(i => i.IncidentId == incidentId);
            if (incident == null)
            {
                throw NotFound();
            }

            // closed incidents can't be changed
            if (incident.Status == "Closed")
            {
                throw Forbidden("Closed incidents are read-only.");
            }

            if (request == null || request.AssignedTo == null)
            {
                throw ValidationError("Choose a responder to assign.", "assigned_to");
            }

            // the new responder has to exist, be active, and be IT Staff or Administrator
            int responderId = request.AssignedTo.Value;
            User? responder = _db.Users.FirstOrDefault(u => u.UserId == responderId);
            if (responder == null || !responder.IsActive || (responder.Role != "IT Staff" && responder.Role != "Administrator"))
            {
                throw ValidationError("The responder must be an active IT Staff or Administrator.", "assigned_to");
            }

            // already assigned to this person, nothing to change
            if (incident.AssignedTo == responder.UserId)
            {
                return new AssignmentResponse
                {
                    IncidentId = incident.IncidentId,
                    AssignedTo = responder.UserId,
                    UpdatedAt = ToIso(incident.UpdatedAt)
                };
            }

            int? oldAssignee = incident.AssignedTo;
            incident.AssignedTo = responder.UserId;
            _history.RecordHistory(incident.IncidentId, currentUser.UserId, "assigned_to", oldAssignee?.ToString(), responder.UserId.ToString());
            _notifications.NotifyUser(responder.UserId, incident.IncidentId, "Incident #" + incident.IncidentId + " was assigned to you.");
            _checklist.InitializeChecklistForIncident(incident.IncidentId, incident.Type);
            _db.SaveChanges();

            return new AssignmentResponse
            {
                IncidentId = incident.IncidentId,
                AssignedTo = responder.UserId,
                UpdatedAt = ToIso(incident.UpdatedAt)
            };
        }

        // =====================================================
        // FR-005: Status Lifecycle
        // =====================================================
        public StatusResponse ChangeStatus(int incidentId, StatusRequest? request, User? currentUser)
        {
            // login, 404, ownership and closed checks
            Incident incident = LoadIncidentForUpdate(incidentId, currentUser,
                "Only the assigned responder or an Administrator can change the status.");

            if (request == null || string.IsNullOrWhiteSpace(request.Status))
            {
                throw ValidationError("Choose a status.", "status");
            }

            // find the real status name (so "investigating" still works)
            string wantedStatus = request.Status.Trim();
            string? newStatus = AllStatuses.FirstOrDefault(s => s.Equals(wantedStatus, StringComparison.OrdinalIgnoreCase));
            if (newStatus == null)
            {
                throw ValidationError("Status must be Open, Investigating, Resolved or Closed.", "status");
            }

            // nobody can close from here, only the FR-013 closure review can
            if (newStatus == "Closed")
            {
                throw Forbidden("Only an Administrator can close an incident.");
            }

            string oldStatus = incident.Status;
            int oldStep = Array.IndexOf(StatusFlow, oldStatus);
            int newStep = Array.IndexOf(StatusFlow, newStatus);

            if (oldStep == -1)
            {
                throw ValidationError("The incident has an unknown status.", "status");
            }

            bool isReopen = false;

            if (newStep == oldStep)
            {
                throw ValidationError("The incident is already " + oldStatus + ".", "status");
            }
            else if (newStep > oldStep)
            {
                // moving forward
                if (oldStatus == "Open" && incident.AssignedTo == null)
                {
                    throw ValidationError("Assign a responder before changing the status.", "status");
                }

                if (newStep - oldStep > 1)
                {
                    throw ValidationError("Status must move one step at a time.", "status");
                }

                if (newStatus == "Resolved")
                {
                    // the resolution has to be saved first (FR-006)
                    CheckResolutionFields(incident.IncidentId, incident.ResolutionOutcome, incident.ResolutionSummary,
                        incident.ActionTaken, incident.RootCause, incident.EscalatedTo, incident.DuplicateOf);
                }
            }
            else
            {
                // moving backward, only Resolved -> Investigating (reopen) is allowed
                if (oldStatus != "Resolved" || newStatus != "Investigating")
                {
                    throw ValidationError("Only a Resolved incident can be reopened to Investigating.", "status");
                }

                if (string.IsNullOrWhiteSpace(request.Reason))
                {
                    throw ValidationError("Enter a reason for reopening the incident.", "reason");
                }

                isReopen = true;
            }

            incident.Status = newStatus;
            _history.RecordHistory(incident.IncidentId, currentUser!.UserId, "status", oldStatus, newStatus);

            if (isReopen)
            {
                // also log the reason, and tell the responder (if somebody else reopened it)
                _history.RecordHistory(incident.IncidentId, currentUser.UserId, "reopen_reason", null, request.Reason!.Trim());

                if (incident.AssignedTo != null)
                {
                    _notifications.NotifyUser(incident.AssignedTo.Value, incident.IncidentId,
                        "Incident #" + incident.IncidentId + " was returned to Investigating.");
                }
            }

            if (newStatus == "Investigating" && !isReopen)
                _notifications.NotifyUser(incident.ReportedBy, incidentId, $"Investigation started for incident #{incidentId}.");

            if (newStatus == "Resolved")
            {
                if (incident.ReporterFeedback is "Fixed" or "Not fixed" or "No response")
                {
                    _history.RecordHistory(incidentId, currentUser.UserId, "reporter_feedback", incident.ReporterFeedback, "Not asked");
                    incident.ReporterFeedback = "Not asked";
                }
                _notifications.NotifyUser(incident.ReportedBy, incident.IncidentId,
                    "Incident #" + incident.IncidentId + " was resolved. Please tell us if the problem is fixed.");
                _notifications.NotifyAdministrators(incident.IncidentId,
                    "Incident #" + incident.IncidentId + " is resolved and waiting for closure review.");
            }

            _db.SaveChanges();

            return new StatusResponse
            {
                IncidentId = incident.IncidentId,
                Status = incident.Status,
                UpdatedAt = ToIso(incident.UpdatedAt)
            };
        }

        // =====================================================
        // FR-006: Resolution Outcome & Details
        // =====================================================
        public ResolutionResponse SaveResolution(int incidentId, ResolutionRequest? request, User? currentUser)
        {
            Incident incident = LoadIncidentForUpdate(incidentId, currentUser,
                "Only the assigned responder or an Administrator can update the resolution.");

            // an empty body just fails the outcome check below
            if (request == null)
            {
                request = new ResolutionRequest();
            }

            string outcome = CheckResolutionFields(incident.IncidentId, request.ResolutionOutcome, request.ResolutionSummary,
                request.ActionTaken, request.RootCause, request.EscalatedTo, request.DuplicateOf);

            // keep the old values so we can log what changed
            string? oldOutcome = incident.ResolutionOutcome;
            string? oldSummary = incident.ResolutionSummary;
            string? oldAction = incident.ActionTaken;
            string? oldRootCause = incident.RootCause;
            string? oldEscalatedTo = incident.EscalatedTo;
            int? oldDuplicateOf = incident.DuplicateOf;

            incident.ResolutionOutcome = outcome;
            incident.ResolutionSummary = (request.ResolutionSummary ?? "").Trim();
            incident.ActionTaken = (request.ActionTaken ?? "").Trim();
            incident.RootCause = (request.RootCause ?? "").Trim();

            // only keep escalated_to / duplicate_of when the outcome needs them
            if (outcome == "Escalated")
            {
                incident.EscalatedTo = (request.EscalatedTo ?? "").Trim();
            }
            else
            {
                incident.EscalatedTo = null;
            }

            if (outcome == "Duplicate")
            {
                incident.DuplicateOf = request.DuplicateOf;
            }
            else
            {
                incident.DuplicateOf = null;
            }

            int userId = currentUser!.UserId;
            RecordIfChanged(incident.IncidentId, userId, "resolution_outcome", oldOutcome, incident.ResolutionOutcome);
            RecordIfChanged(incident.IncidentId, userId, "resolution_summary", oldSummary, incident.ResolutionSummary);
            RecordIfChanged(incident.IncidentId, userId, "action_taken", oldAction, incident.ActionTaken);
            RecordIfChanged(incident.IncidentId, userId, "root_cause", oldRootCause, incident.RootCause);
            RecordIfChanged(incident.IncidentId, userId, "escalated_to", oldEscalatedTo, incident.EscalatedTo);
            RecordIfChanged(incident.IncidentId, userId, "duplicate_of", oldDuplicateOf?.ToString(), incident.DuplicateOf?.ToString());

            if (_db.Entry(incident).State == Microsoft.EntityFrameworkCore.EntityState.Modified)
                _notifications.NotifyAdministrators(incidentId, $"Resolution details updated for incident #{incidentId}.");

            _db.SaveChanges();

            return new ResolutionResponse
            {
                IncidentId = incident.IncidentId,
                ResolutionSaved = true
            };
        }

        // =====================================================
        // shared helpers
        // =====================================================

        // used by status + resolution: login check, find incident, only assigned responder/admin, not closed
        private Incident LoadIncidentForUpdate(int incidentId, User? currentUser, string forbiddenMessage)
        {
            if (currentUser == null)
            {
                throw Unauthenticated();
            }

            Incident? incident = _db.Incidents.FirstOrDefault(i => i.IncidentId == incidentId);
            if (incident == null)
            {
                throw NotFound();
            }

            // admin OR the person the incident is assigned to
            if (currentUser.Role != "Administrator" && (currentUser.Role != "IT Staff" || incident.AssignedTo != currentUser.UserId))
            {
                throw Forbidden(forbiddenMessage);
            }

            if (incident.Status == "Closed")
            {
                throw Forbidden("Closed incidents are read-only.");
            }

            return incident;
        }

        // checks the FR-006 rules, returns the clean outcome name if everything is okay
        private string CheckResolutionFields(int incidentId, string? outcome, string? summary, string? action,
            string? rootCause, string? escalatedTo, int? duplicateOf)
        {
            string? cleanOutcome = null;
            if (!string.IsNullOrWhiteSpace(outcome))
            {
                string wanted = outcome.Trim();
                cleanOutcome = ResolutionOutcomes.FirstOrDefault(o => o.Equals(wanted, StringComparison.OrdinalIgnoreCase));
            }

            if (cleanOutcome == null)
            {
                throw ValidationError("Choose a resolution outcome before marking Resolved.", "resolution_outcome");
            }

            // all 3 text fields are required
            string detailsMessage = "Enter the resolution details before marking Resolved.";
            if (string.IsNullOrWhiteSpace(summary))
            {
                throw ValidationError(detailsMessage, "resolution_summary");
            }
            if (string.IsNullOrWhiteSpace(action))
            {
                throw ValidationError(detailsMessage, "action_taken");
            }
            if (string.IsNullOrWhiteSpace(rootCause))
            {
                throw ValidationError(detailsMessage, "root_cause");
            }

            if (cleanOutcome == "Escalated" && string.IsNullOrWhiteSpace(escalatedTo))
            {
                throw ValidationError("Enter who the incident was escalated to.", "escalated_to");
            }

            if (cleanOutcome == "Duplicate")
            {
                if (duplicateOf == null)
                {
                    throw ValidationError("Enter the incident this one is a duplicate of.", "duplicate_of");
                }
                if (duplicateOf.Value == incidentId)
                {
                    throw ValidationError("An incident cannot be a duplicate of itself.", "duplicate_of");
                }

                int otherId = duplicateOf.Value;
                bool exists = _db.Incidents.Any(i => i.IncidentId == otherId);
                if (!exists)
                {
                    throw ValidationError("The duplicate incident does not exist.", "duplicate_of");
                }
            }

            return cleanOutcome;
        }

        // only logs when the value really changed
        private void RecordIfChanged(int incidentId, int changedBy, string field, string? oldVal, string? newVal)
        {
            if (oldVal != newVal)
            {
                _history.RecordHistory(incidentId, changedBy, field, oldVal, newVal);
            }
        }

        // turns the saved UTC time into ISO 8601 in Philippine time, like 2026-10-24T09:20:05+08:00
        public static string ToIso(DateTime savedTime)
        {
            DateTime utc = DateTime.SpecifyKind(savedTime, DateTimeKind.Utc);
            DateTimeOffset manila = new DateTimeOffset(utc).ToOffset(TimeSpan.FromHours(8));
            return manila.ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
        }

        private static IncidentLifecycleException Unauthenticated()
        {
            return new IncidentLifecycleException(401, "UNAUTHENTICATED", "You must be logged in.");
        }

        private static IncidentLifecycleException Forbidden(string message)
        {
            return new IncidentLifecycleException(403, "FORBIDDEN", message);
        }

        private static IncidentLifecycleException NotFound()
        {
            return new IncidentLifecycleException(404, "NOT_FOUND", "Incident not found.");
        }

        private static IncidentLifecycleException ValidationError(string message, string? field = null)
        {
            return new IncidentLifecycleException(400, "VALIDATION_ERROR", message, field);
        }

    }
}
