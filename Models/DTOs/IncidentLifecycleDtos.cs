using System.Text.Json.Serialization;

namespace CyLog.Models.DTOs
{
    // ---------- FR-004: PUT /api/incidents/{id}/assignment ----------
    public class AssignmentRequest
    {
        [JsonPropertyName("assigned_to")]
        public int? AssignedTo { get; set; }
    }

    public class AssignmentResponse
    {
        [JsonPropertyName("incident_id")]
        public int IncidentId { get; set; }

        [JsonPropertyName("assigned_to")]
        public int AssignedTo { get; set; }

        [JsonPropertyName("updated_at")]
        public string UpdatedAt { get; set; } = "";
    }

    // ---------- FR-005: PATCH /api/incidents/{id}/status ----------
    public class StatusRequest
    {
        [JsonPropertyName("status")]
        public string? Status { get; set; }

        // only needed when reopening (Resolved -> Investigating)
        [JsonPropertyName("reason")]
        public string? Reason { get; set; }
    }

    public class StatusResponse
    {
        [JsonPropertyName("incident_id")]
        public int IncidentId { get; set; }

        [JsonPropertyName("status")]
        public string Status { get; set; } = "";

        [JsonPropertyName("updated_at")]
        public string UpdatedAt { get; set; } = "";
    }

    // ---------- FR-006: PUT /api/incidents/{id}/resolution ----------
    public class ResolutionRequest
    {
        [JsonPropertyName("resolution_outcome")]
        public string? ResolutionOutcome { get; set; }

        [JsonPropertyName("resolution_summary")]
        public string? ResolutionSummary { get; set; }

        [JsonPropertyName("action_taken")]
        public string? ActionTaken { get; set; }

        [JsonPropertyName("root_cause")]
        public string? RootCause { get; set; }

        // only needed when outcome is Escalated
        [JsonPropertyName("escalated_to")]
        public string? EscalatedTo { get; set; }

        // only needed when outcome is Duplicate
        [JsonPropertyName("duplicate_of")]
        public int? DuplicateOf { get; set; }
    }

    public class ResolutionResponse
    {
        [JsonPropertyName("incident_id")]
        public int IncidentId { get; set; }

        [JsonPropertyName("resolution_saved")]
        public bool ResolutionSaved { get; set; }
    }

    // ---------- error format used by every endpoint ----------
    public class ErrorResponse
    {
        [JsonPropertyName("error")]
        public ErrorDetails Error { get; set; } = new ErrorDetails();
    }

    public class ErrorDetails
    {
        [JsonPropertyName("code")]
        public string Code { get; set; } = "";

        [JsonPropertyName("message")]
        public string Message { get; set; } = "";

        // left out of the JSON when there is no field
        [JsonPropertyName("field")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string? Field { get; set; }
    }
}
