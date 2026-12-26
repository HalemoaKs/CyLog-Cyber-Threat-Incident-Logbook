using System.Globalization;
using System.Text.Json;
using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;

namespace CyLog.Services
{
    // FR-003: Incident reporting (POST /api/incidents) and single incident detail (GET /api/incidents/{id})
    public class IncidentService
    {
        private readonly AppDbContext _db;
        private readonly IPhishingAnalyzer _analyzer;
        private readonly IncidentHistoryService _history;
        private readonly ResponseTargetCalculator _targetCalculator;
        private readonly ChecklistService _checklist;
        private readonly NotificationService _notifications;

        // BR-1: allowed incident types
        private static readonly string[] AllowedTypes =
        {
            "Phishing",
            "Malware",
            "Unauthorized Access",
            "Data Loss or Leak",
            "Lost or Stolen Device",
            "Password Compromise",
            "Other"
        };

        // BR-2: allowed severities
        private static readonly string[] AllowedSeverities =
        {
            "Low",
            "Medium",
            "High",
            "Critical"
        };

        private const int MaxDescriptionLength = 2000;

        public IncidentService(
            AppDbContext db,
            IPhishingAnalyzer analyzer,
            IncidentHistoryService history,
            NotificationService notifications,
            ResponseTargetCalculator? targetCalculator = null,
            ChecklistService? checklist = null)
        {
            _db = db;
            _analyzer = analyzer;
            _history = history;
            _targetCalculator = targetCalculator ?? new ResponseTargetCalculator(db);
            _checklist = checklist ?? new ChecklistService(db, history, notifications);
            _notifications = notifications;
        }

        // =====================================================
        // FR-003: Submit a new incident report
        // =====================================================
        public CreateIncidentResponse CreateIncident(CreateIncidentRequest? request, User? currentUser, DateTime? nowUtc = null)
        {
            if (currentUser == null)
            {
                throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "You must be logged in.");
            }

            if (request == null)
            {
                throw ValidationError("Please fill in incident date.", "incident_date");
            }

            // validate incident_date (required, YYYY-MM-DD, not in the future - BR-6)
            string rawDate = (request.IncidentDate ?? "").Trim();
            if (rawDate == "")
            {
                throw ValidationError("Please fill in incident date.", "incident_date");
            }

            if (!DateTime.TryParseExact(rawDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsedDate))
            {
                throw ValidationError("Enter a valid date in YYYY-MM-DD format.", "incident_date");
            }

            DateTime now = nowUtc ?? DateTime.UtcNow;
            DateTime manilaToday = new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Utc))
                .ToOffset(TimeSpan.FromHours(8))
                .Date;

            if (parsedDate.Date > manilaToday)
            {
                throw ValidationError("The incident date cannot be in the future.", "incident_date");
            }

            // validate description (required, max 2,000 characters)
            string description = (request.Description ?? "").Trim();
            if (description == "")
            {
                throw ValidationError("Please fill in description.", "description");
            }

            if (description.Length > MaxDescriptionLength)
            {
                throw ValidationError("Description is too long (maximum 2,000 characters).", "description");
            }

            // validate type (required, BR-1)
            string rawType = (request.Type ?? "").Trim();
            if (rawType == "")
            {
                throw ValidationError("Please fill in type.", "type");
            }

            string? cleanType = NormalizeValue(rawType, AllowedTypes);
            if (cleanType == null)
            {
                throw ValidationError("Choose a valid incident type.", "type");
            }

            // validate severity (required, BR-2)
            string rawSeverity = (request.Severity ?? "").Trim();
            if (rawSeverity == "")
            {
                throw ValidationError("Please fill in severity.", "severity");
            }

            string? cleanSeverity = NormalizeValue(rawSeverity, AllowedSeverities);
            if (cleanSeverity == null)
            {
                throw ValidationError("Choose a valid severity (Low, Medium, High, or Critical).", "severity");
            }

            string? rawEmailText = string.IsNullOrWhiteSpace(request.EmailText) ? null : request.EmailText.Trim();
            string? maskedEmailText = rawEmailText == null ? null : PhishingService.MaskSensitiveData(rawEmailText);

            // BR-7 & FR-010: automatically check for phishing indicators without ever blocking submission
            PhishingAnalysisResult? analysisResult = null;
            bool analyzerFailed = false;
            try
            {
                analysisResult = _analyzer.Analyze(description, rawEmailText);
            }
            catch (Exception)
            {
                analyzerFailed = true;
            }

            string? phishingLabel = null;
            string? phishingReview = null;
            if (!analyzerFailed && analysisResult != null)
            {
                if (analysisResult.IsPossiblePhishing)
                {
                    phishingLabel = "Possible Phishing";
                    phishingReview = "Unreviewed";
                }
                else
                {
                    phishingLabel = "None";
                }
            }

            Incident incident = new Incident
            {
                IncidentDate = DateTime.SpecifyKind(parsedDate.Date, DateTimeKind.Utc),
                Description = description,
                Type = cleanType,
                Severity = cleanSeverity,
                ReportedBy = currentUser.UserId,
                AssignedTo = null,
                Status = "Open",
                EmailText = maskedEmailText,
                PhishingLabel = phishingLabel,
                PhishingReview = phishingReview,
                ReporterFeedback = "Not asked",
                CreatedAt = now,
                RespondBy = _targetCalculator.CalculateRespondBy(now, cleanSeverity)
            };

            // Also cover direct service calls outside the API transaction.
            using var transaction = _db.Database.CurrentTransaction == null ? _db.Database.BeginTransaction() : null;
            _db.Incidents.Add(incident);
            _db.SaveChanges();

            _history.RecordHistory(incident.IncidentId, currentUser.UserId, "status", null, incident.Status);
            _notifications.NotifyAdministrators(incident.IncidentId, $"Incident #{incident.IncidentId} was reported.");

            // save linked phishing_analyses row + history entry when flagged as Possible Phishing (FSD Section 7 & BR-8)
            if (!analyzerFailed && analysisResult != null && analysisResult.IsPossiblePhishing)
            {
                string excerptSource = rawEmailText ?? description;
                string maskedExcerpt = PhishingService.MaskSensitiveData(excerptSource);
                if (maskedExcerpt.Length > 500)
                {
                    maskedExcerpt = maskedExcerpt.Substring(0, 500);
                }

                PhishingAnalysis record = new PhishingAnalysis
                {
                    AnalyzedBy = currentUser.UserId,
                    EmailExcerpt = maskedExcerpt,
                    RiskLevel = analysisResult.RiskLevel,
                    Indicators = JsonSerializer.Serialize(analysisResult.Indicators),
                    IncidentId = incident.IncidentId,
                    CreatedAt = now
                };

                _db.PhishingAnalyses.Add(record);
                _history.RecordHistory(incident.IncidentId, currentUser.UserId, "phishing_label", null, "Possible Phishing");
            }
            _db.SaveChanges();
            if (transaction != null)
            {
                transaction.Commit();
                _notifications.SendPendingEmails();
            }

            CreateIncidentResponse response = new CreateIncidentResponse
            {
                IncidentId = incident.IncidentId,
                Status = incident.Status,
                AssignedTo = incident.AssignedTo,
                ReportedBy = incident.ReportedBy,
                CreatedAt = IncidentLifecycleService.ToIso(incident.CreatedAt),
                RespondBy = incident.RespondBy.HasValue ? IncidentLifecycleService.ToIso(incident.RespondBy.Value) : null
            };

            if (!analyzerFailed && analysisResult != null && analysisResult.IsPossiblePhishing)
            {
                response.PhishingLabel = "Possible Phishing";
                response.RiskLevel = analysisResult.RiskLevel;
                response.Indicators = analysisResult.Indicators;
                response.Message = "Your report was saved and marked Possible Phishing. IT will review it.";
            }
            else if (analyzerFailed)
            {
                response.Message = "Your report was saved. The email check is unavailable, so IT will review it manually.";
            }

            return response;
        }

        // =====================================================
        // FR-003: View a single incident with resolution details
        // =====================================================
        public IncidentDetailResponse GetIncidentById(int incidentId, User? currentUser, DateTime? nowUtc = null)
        {
            if (currentUser == null)
            {
                throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "You must be logged in.");
            }

            Incident? incident = _db.Incidents.FirstOrDefault(i => i.IncidentId == incidentId);
            if (incident == null)
            {
                throw new IncidentLifecycleException(404, "NOT_FOUND", "Incident not found.");
            }

            // FSD Section 4 & 7: Reporters can only view their own incidents; IT Staff & Admins can view all
            if (currentUser.Role == "Reporter" && incident.ReportedBy != currentUser.UserId)
            {
                throw new IncidentLifecycleException(403, "FORBIDDEN", "You do not have permission to view this page.");
            }

            DateTime now = nowUtc ?? DateTime.UtcNow;
            _targetCalculator.NotifyOverdueIncidents(_notifications, now);

            ChecklistProgressDto? checklistSummary = null;
            if (currentUser.Role == "IT Staff" || currentUser.Role == "Administrator")
            {
                checklistSummary = _checklist.GetChecklistSummary(incident.IncidentId);
            }

            return new IncidentDetailResponse
            {
                IncidentId = incident.IncidentId,
                IncidentDate = incident.IncidentDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Description = incident.Description,
                Type = incident.Type,
                Severity = incident.Severity,
                Status = incident.Status,
                ReportedBy = incident.ReportedBy,
                AssignedTo = incident.AssignedTo,
                ResolutionOutcome = incident.ResolutionOutcome,
                ResolutionSummary = incident.ResolutionSummary,
                ActionTaken = incident.ActionTaken,
                RootCause = incident.RootCause,
                EscalatedTo = incident.EscalatedTo,
                DuplicateOf = incident.DuplicateOf,
                EmailText = incident.EmailText,
                PhishingLabel = incident.PhishingLabel,
                PhishingReview = incident.PhishingReview,
                ReporterFeedback = incident.ReporterFeedback,
                ClosedBy = incident.ClosedBy,
                ClosureNote = incident.ClosureNote,
                RespondBy = incident.RespondBy.HasValue ? IncidentLifecycleService.ToIso(incident.RespondBy.Value) : null,
                CreatedAt = IncidentLifecycleService.ToIso(incident.CreatedAt),
                UpdatedAt = IncidentLifecycleService.ToIso(incident.UpdatedAt),
                ClosedAt = incident.ClosedAt.HasValue ? IncidentLifecycleService.ToIso(incident.ClosedAt.Value) : null,
                IsOverdue = ResponseTargetCalculator.IsOverdue(incident, now),
                Checklist = checklistSummary
            };
        }

        private static string? NormalizeValue(string input, string[] allowed)
        {
            foreach (string item in allowed)
            {
                if (item.Equals(input, StringComparison.OrdinalIgnoreCase))
                {
                    return item;
                }
            }

            return null;
        }

        private static IncidentLifecycleException ValidationError(string message, string? field = null)
        {
            return new IncidentLifecycleException(400, "VALIDATION_ERROR", message, field);
        }
    }
}
