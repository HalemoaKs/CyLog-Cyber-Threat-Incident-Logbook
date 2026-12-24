using System.Text.Json.Serialization;

namespace CyLog.Models.DTOs
{
    // ---------- FR-003: POST /api/incidents ----------
    public class CreateIncidentRequest
    {
        [JsonPropertyName("incident_date")]
        public string? IncidentDate { get; set; }

        [JsonPropertyName("description")]
        public string? Description { get; set; }

        [JsonPropertyName("type")]
        public string? Type { get; set; }

        [JsonPropertyName("severity")]
        public string? Severity { get; set; }

        [JsonPropertyName("email_text")]
        public string? EmailText { get; set; }
    }

    public class CreateIncidentResponse
    {
        [JsonPropertyName("incident_id")]
        public int IncidentId { get; set; }

        [JsonPropertyName("status")]
        public string Status { get; set; } = "Open";

        [JsonPropertyName("assigned_to")]
        public int? AssignedTo { get; set; }

        [JsonPropertyName("reported_by")]
        public int ReportedBy { get; set; }

        [JsonPropertyName("created_at")]
        public string CreatedAt { get; set; } = "";

        [JsonPropertyName("respond_by")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? RespondBy { get; set; }

        // included when the report is labeled Possible Phishing (FSD Section 7)
        [JsonPropertyName("phishing_label")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? PhishingLabel { get; set; }

        [JsonPropertyName("risk_level")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? RiskLevel { get; set; }

        [JsonPropertyName("indicators")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<string>? Indicators { get; set; }

        // included when labeled Possible Phishing or when the phishing check was unavailable (FSD Section 8)
        [JsonPropertyName("message")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Message { get; set; }
    }

    // ---------- FR-003: GET /api/incidents/{id} ----------
    public class IncidentDetailResponse
    {
        [JsonPropertyName("incident_id")]
        public int IncidentId { get; set; }

        [JsonPropertyName("incident_date")]
        public string IncidentDate { get; set; } = "";

        [JsonPropertyName("description")]
        public string Description { get; set; } = "";

        [JsonPropertyName("type")]
        public string Type { get; set; } = "";

        [JsonPropertyName("severity")]
        public string Severity { get; set; } = "";

        [JsonPropertyName("status")]
        public string Status { get; set; } = "";

        [JsonPropertyName("reported_by")]
        public int ReportedBy { get; set; }

        [JsonPropertyName("assigned_to")]
        public int? AssignedTo { get; set; }

        [JsonPropertyName("resolution_outcome")]
        public string? ResolutionOutcome { get; set; }

        [JsonPropertyName("resolution_summary")]
        public string? ResolutionSummary { get; set; }

        [JsonPropertyName("action_taken")]
        public string? ActionTaken { get; set; }

        [JsonPropertyName("root_cause")]
        public string? RootCause { get; set; }

        [JsonPropertyName("escalated_to")]
        public string? EscalatedTo { get; set; }

        [JsonPropertyName("duplicate_of")]
        public int? DuplicateOf { get; set; }

        [JsonPropertyName("email_text")]
        public string? EmailText { get; set; }

        [JsonPropertyName("phishing_label")]
        public string? PhishingLabel { get; set; }

        [JsonPropertyName("phishing_review")]
        public string? PhishingReview { get; set; }

        [JsonPropertyName("reporter_feedback")]
        public string? ReporterFeedback { get; set; }

        [JsonPropertyName("closed_by")]
        public int? ClosedBy { get; set; }

        [JsonPropertyName("closure_note")]
        public string? ClosureNote { get; set; }

        [JsonPropertyName("respond_by")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? RespondBy { get; set; }

        [JsonPropertyName("created_at")]
        public string CreatedAt { get; set; } = "";

        [JsonPropertyName("updated_at")]
        public string UpdatedAt { get; set; } = "";

        [JsonPropertyName("closed_at")]
        public string? ClosedAt { get; set; }

        // FR-019: true when status is Open and past respond_by
        [JsonPropertyName("is_overdue")]
        public bool IsOverdue { get; set; }

        // FR-017: checklist progress and incomplete steps (shown to IT Staff & Administrators)
        [JsonPropertyName("checklist")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ChecklistProgressDto? Checklist { get; set; }
    }
}
