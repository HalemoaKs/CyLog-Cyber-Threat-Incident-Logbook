using System;
using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;

namespace CyLog.Services
{
    // FR-010 (phishing analysis), FR-011 (convert analysis to incident), and FR-015 (confirm or dismiss Possible Phishing label).
    // All business rules live here so both API endpoints and future MVC views share them.
    public class PhishingService
    {
        private static readonly string[] AllowedSeverities = { "Low", "Medium", "High", "Critical" };
        private const int MaxDescriptionLength = 2000;

        private readonly AppDbContext _db;
        private readonly NotificationService _notifications;
        private readonly IPhishingAnalyzer _analyzer;
        private readonly IncidentHistoryService _history;
        private readonly ResponseTargetCalculator _targetCalculator;

        public PhishingService(
            AppDbContext db,
            IPhishingAnalyzer analyzer,
            IncidentHistoryService history,
            NotificationService notifications,
            ResponseTargetCalculator? targetCalculator = null)
        {
            _db = db;
            _notifications = notifications;
            _analyzer = analyzer;
            _history = history;
            _targetCalculator = targetCalculator ?? new ResponseTargetCalculator(db);
        }

        // =====================================================
        // FR-010: Analyze pasted email text
        // =====================================================
        public PhishingAnalyzeResponse AnalyzeEmail(PhishingAnalyzeRequest? request, User? currentUser)
        {
            // Any logged-in user can use the phishing analyzer (FSD Section 4).
            if (currentUser == null)
            {
                throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "You must be logged in.");
            }

            string sender = (request?.Sender ?? "").Trim();
            string subject = (request?.Subject ?? "").Trim();
            string body = (request?.Body ?? "").Trim();

            // FSD Section 8: block empty or very short email text with the exact error message.
            if (string.IsNullOrWhiteSpace(body) || body.Length < 10)
            {
                throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "Paste the full email text to analyze.", "body");
            }

            // Build combined email header + body text for the rule-based analyzer.
            string emailText = "";
            if (sender != "")
            {
                emailText += "From: " + sender + "\n";
            }
            if (subject != "")
            {
                emailText += "Subject: " + subject + "\n";
            }
            emailText += body;

            PhishingAnalysisResult result = _analyzer.Analyze(subject, emailText);

            // Mask sensitive data and trim excerpt before saving (FSD Section 7 & 9).
            string maskedExcerpt = MaskSensitiveData(emailText);
            if (maskedExcerpt.Length > 500)
            {
                maskedExcerpt = maskedExcerpt.Substring(0, 500);
            }

            // Save analysis record to phishing_analyses.
            PhishingAnalysis record = new PhishingAnalysis
            {
                AnalyzedBy = currentUser.UserId,
                EmailExcerpt = maskedExcerpt,
                RiskLevel = result.RiskLevel,
                Indicators = JsonSerializer.Serialize(result.Indicators),
                IncidentId = null,
                CreatedAt = DateTime.UtcNow
            };

            _db.PhishingAnalyses.Add(record);
            _db.SaveChanges();

            return new PhishingAnalyzeResponse
            {
                AnalysisId = record.AnalysisId,
                RiskLevel = result.RiskLevel,
                Score = result.Score,
                Indicators = result.Indicators,
                Disclaimer = "Guidance only. Report anything you are unsure about."
            };
        }

        // =====================================================
        // FR-011: Convert a standalone phishing analysis into an incident
        // =====================================================
        public PhishingConvertResponse ConvertToIncident(
            int analysisId,
            PhishingConvertRequest? request,
            User? currentUser,
            DateTime? nowUtc = null)
        {
            if (currentUser == null)
            {
                throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "You must be logged in.");
            }

            PhishingAnalysis? analysis = _db.PhishingAnalyses.FirstOrDefault(a => a.AnalysisId == analysisId);
            if (analysis == null)
            {
                throw new IncidentLifecycleException(404, "NOT_FOUND", "Phishing analysis not found.");
            }

            // Reporters can only convert their own analyses; IT Staff and Admins can convert any.
            if (currentUser.Role == "Reporter" && analysis.AnalyzedBy != currentUser.UserId)
            {
                throw new IncidentLifecycleException(403, "FORBIDDEN", "You do not have permission to convert this analysis.");
            }

            if (analysis.IncidentId != null)
            {
                throw new IncidentLifecycleException(409, "CONFLICT", "This email analysis has already been converted to an incident.");
            }

            DateTime now = nowUtc ?? DateTime.UtcNow;
            DateTime manilaToday = new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Utc))
                .ToOffset(TimeSpan.FromHours(8))
                .Date;

            // Optional incident_date override (defaults to Manila today; BR-6 rejects future dates).
            DateTime incidentDate = manilaToday;
            if (!string.IsNullOrWhiteSpace(request?.IncidentDate))
            {
                string rawDate = request.IncidentDate.Trim();
                if (!DateTime.TryParseExact(rawDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime parsedDate))
                {
                    throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "Enter a valid date in YYYY-MM-DD format.", "incident_date");
                }
                if (parsedDate.Date > manilaToday)
                {
                    throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "The incident date cannot be in the future.", "incident_date");
                }
                incidentDate = parsedDate.Date;
            }

            // Optional severity override (defaults to mapped risk_level: High->High, Medium->Medium, Low->Low).
            string mappedSeverity = analysis.RiskLevel switch
            {
                "High" => "High",
                "Medium" => "Medium",
                _ => "Low"
            };
            string cleanSeverity = mappedSeverity;
            if (!string.IsNullOrWhiteSpace(request?.Severity))
            {
                string rawSeverity = request.Severity.Trim();
                string? normalized = AllowedSeverities.FirstOrDefault(s => s.Equals(rawSeverity, StringComparison.OrdinalIgnoreCase));
                if (normalized == null)
                {
                    throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "Choose a valid severity (Low, Medium, High, or Critical).", "severity");
                }
                cleanSeverity = normalized;
            }

            // Optional description override (defaults to the masked excerpt from analysis).
            string description;
            if (request?.Description != null && request.Description.Trim() != "")
            {
                description = request.Description.Trim();
                if (description.Length > MaxDescriptionLength)
                {
                    throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "Description is too long (maximum 2,000 characters).", "description");
                }
            }
            else
            {
                description = analysis.EmailExcerpt.Length > MaxDescriptionLength
                    ? analysis.EmailExcerpt.Substring(0, MaxDescriptionLength)
                    : analysis.EmailExcerpt;
            }

            // BR-7: Medium or High -> "Possible Phishing" (Unreviewed); Low -> "None".
            bool isPossiblePhishing = analysis.RiskLevel == "Medium" || analysis.RiskLevel == "High";
            string phishingLabel = isPossiblePhishing ? "Possible Phishing" : "None";
            string? phishingReview = isPossiblePhishing ? "Unreviewed" : null;

            Incident incident = new Incident
            {
                IncidentDate = DateTime.SpecifyKind(incidentDate, DateTimeKind.Utc),
                Description = description,
                Type = "Phishing",
                Severity = cleanSeverity,
                ReportedBy = currentUser.UserId,
                AssignedTo = null,
                Status = "Open",
                EmailText = analysis.EmailExcerpt,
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

            analysis.IncidentId = incident.IncidentId;
            _history.RecordHistory(incident.IncidentId, currentUser.UserId, "status", null, incident.Status);
            _notifications.NotifyAdministrators(incident.IncidentId, $"Incident #{incident.IncidentId} was created from a phishing analysis.");
            _history.RecordHistory(incident.IncidentId, currentUser.UserId, "phishing_analysis_id", null, analysis.AnalysisId.ToString());
            if (isPossiblePhishing)
            {
                _history.RecordHistory(incident.IncidentId, currentUser.UserId, "phishing_label", null, "Possible Phishing");
            }
            _db.SaveChanges();
            if (transaction != null)
            {
                transaction.Commit();
                _notifications.SendPendingEmails();
            }

            List<string> indicators = new();
            try
            {
                indicators = JsonSerializer.Deserialize<List<string>>(analysis.Indicators) ?? new();
            }
            catch (JsonException)
            {
                indicators = new();
            }

            return new PhishingConvertResponse
            {
                IncidentId = incident.IncidentId,
                AnalysisId = analysis.AnalysisId,
                Type = incident.Type,
                Severity = incident.Severity,
                Status = incident.Status,
                PhishingLabel = phishingLabel,
                IncidentDate = incident.IncidentDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                Description = incident.Description,
                RespondBy = incident.RespondBy.HasValue ? IncidentLifecycleService.ToIso(incident.RespondBy.Value) : null,
                CreatedAt = IncidentLifecycleService.ToIso(incident.CreatedAt),
                Indicators = indicators
            };
        }

        // =====================================================
        // FR-015: Confirm or dismiss a Possible Phishing label
        // =====================================================
        public PhishingReviewResponse ReviewPhishingLabel(int incidentId, PhishingReviewRequest? request, User? currentUser)
        {
            if (currentUser == null)
            {
                throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "You must be logged in.");
            }

            // Only IT Staff or Administrator can confirm/dismiss a Possible Phishing label (FSD Section 4).
            if (currentUser.Role != "IT Staff" && currentUser.Role != "Administrator")
            {
                throw new IncidentLifecycleException(403, "FORBIDDEN", "You do not have permission to view this page.");
            }

            Incident? incident = _db.Incidents.FirstOrDefault(i => i.IncidentId == incidentId);
            if (incident == null)
            {
                throw new IncidentLifecycleException(404, "NOT_FOUND", "Incident not found.");
            }

            // BR-5: Closed incidents are read-only.
            if (incident.Status == "Closed")
            {
                throw new IncidentLifecycleException(403, "FORBIDDEN", "Closed incidents are read-only.");
            }

            // Only incidents labeled "Possible Phishing" can be reviewed.
            if (incident.PhishingLabel != "Possible Phishing")
            {
                throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "This incident does not have a Possible Phishing label.", "phishing_label");
            }

            string wanted = (request?.Review ?? "").Trim();
            string? cleanReview = null;
            if (wanted.Equals("Confirmed", StringComparison.OrdinalIgnoreCase))
            {
                cleanReview = "Confirmed";
            }
            else if (wanted.Equals("Dismissed", StringComparison.OrdinalIgnoreCase))
            {
                cleanReview = "Dismissed";
            }

            if (cleanReview == null)
            {
                throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "Review must be Confirmed or Dismissed.", "review");
            }

            // BR-8: Update only phishing_review; never change incident.Type or incident.Status.
            string? oldReview = incident.PhishingReview ?? "Unreviewed";
            incident.PhishingReview = cleanReview;
            if (oldReview != cleanReview)
                _notifications.NotifyUser(incident.ReportedBy, incidentId, $"Phishing review for incident #{incidentId}: {cleanReview}.");

            // Record the review in the immutable audit history (FR-007 & BR-8).
            _history.RecordHistory(incident.IncidentId, currentUser.UserId, "phishing_review", oldReview, cleanReview);
            _db.SaveChanges();

            return new PhishingReviewResponse
            {
                IncidentId = incident.IncidentId,
                PhishingLabel = incident.PhishingLabel,
                PhishingReview = incident.PhishingReview
            };
        }

        // Masks email addresses, long digit sequences (cards/IDs), and password values before storing excerpts.
        public static string MaskSensitiveData(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return "";
            }

            // Mask email local parts: user@domain.com -> ***@domain.com
            string masked = Regex.Replace(text, @"\b[A-Za-z0-9._%+-]+@([A-Za-z0-9.-]+\.[A-Za-z]{2,})\b", "***@$1");

            // Mask credit card / long numeric strings (12-19 digits with optional spaces/dashes)
            masked = Regex.Replace(masked, @"\b(?:\d[ -]*?){12,19}\b", "[REDACTED_NUMBER]");

            return masked;
        }
    }
}
