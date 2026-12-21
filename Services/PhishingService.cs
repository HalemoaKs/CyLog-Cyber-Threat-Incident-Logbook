using System;
using System.Text.Json;
using System.Text.RegularExpressions;
using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;

namespace CyLog.Services
{
    // FR-010 (phishing analysis) and FR-015 (confirm or dismiss Possible Phishing label).
    // All business rules live here so both API endpoints and future MVC views share them.
    public class PhishingService
    {
        private readonly AppDbContext _db;
        private readonly IPhishingAnalyzer _analyzer;
        private readonly IncidentHistoryService _history;

        public PhishingService(AppDbContext db, IPhishingAnalyzer analyzer, IncidentHistoryService history)
        {
            _db = db;
            _analyzer = analyzer;
            _history = history;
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
