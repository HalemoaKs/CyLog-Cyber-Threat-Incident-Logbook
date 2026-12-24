using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace CyLog.Models.DTOs
{
    // FR-010: request body for POST /api/phishing/analyze
    public class PhishingAnalyzeRequest
    {
        [JsonPropertyName("sender")]
        public string? Sender { get; set; }

        [JsonPropertyName("subject")]
        public string? Subject { get; set; }

        [JsonPropertyName("body")]
        public string? Body { get; set; }
    }

    // FR-010: response body for POST /api/phishing/analyze
    public class PhishingAnalyzeResponse
    {
        [JsonPropertyName("analysis_id")]
        public int AnalysisId { get; set; }

        [JsonPropertyName("risk_level")]
        public string RiskLevel { get; set; } = "Low";

        [JsonPropertyName("score")]
        public int Score { get; set; }

        [JsonPropertyName("indicators")]
        public List<string> Indicators { get; set; } = new();

        // FSD Section 7: always show guidance-only disclaimer
        [JsonPropertyName("disclaimer")]
        public string Disclaimer { get; set; } = "Guidance only. Report anything you are unsure about.";
    }

    // FR-015: request body for PATCH /api/incidents/{id}/phishing-review
    public class PhishingReviewRequest
    {
        // "Confirmed" or "Dismissed"
        [JsonPropertyName("review")]
        public string? Review { get; set; }
    }

    // FR-015: response body for PATCH /api/incidents/{id}/phishing-review
    public class PhishingReviewResponse
    {
        [JsonPropertyName("incident_id")]
        public int IncidentId { get; set; }

        [JsonPropertyName("phishing_label")]
        public string? PhishingLabel { get; set; }

        [JsonPropertyName("phishing_review")]
        public string? PhishingReview { get; set; }
    }

    // FR-011: optional overrides for POST /api/phishing/{analysis_id}/convert
    public class PhishingConvertRequest
    {
        [JsonPropertyName("incident_date")]
        public string? IncidentDate { get; set; }

        [JsonPropertyName("description")]
        public string? Description { get; set; }

        // Optional override; defaults to mapped risk_level (Low/Medium/High)
        [JsonPropertyName("severity")]
        public string? Severity { get; set; }
    }

    // FR-011: response body for POST /api/phishing/{analysis_id}/convert (HTTP 201)
    public class PhishingConvertResponse
    {
        [JsonPropertyName("incident_id")]
        public int IncidentId { get; set; }

        [JsonPropertyName("analysis_id")]
        public int AnalysisId { get; set; }

        [JsonPropertyName("type")]
        public string Type { get; set; } = "Phishing";

        [JsonPropertyName("severity")]
        public string Severity { get; set; } = "Low";

        [JsonPropertyName("status")]
        public string Status { get; set; } = "Open";

        [JsonPropertyName("phishing_label")]
        public string PhishingLabel { get; set; } = "None";

        [JsonPropertyName("incident_date")]
        public string IncidentDate { get; set; } = "";

        [JsonPropertyName("description")]
        public string Description { get; set; } = "";

        [JsonPropertyName("respond_by")]
        public string? RespondBy { get; set; }

        [JsonPropertyName("created_at")]
        public string CreatedAt { get; set; } = "";

        [JsonPropertyName("indicators")]
        public List<string> Indicators { get; set; } = new();
    }
}
