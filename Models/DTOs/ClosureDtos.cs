using System.Text.Json.Serialization;

namespace CyLog.Models.DTOs
{
    // FR-013: request body for POST /api/incidents/{id}/closure-review
    public class ClosureReviewRequest
    {
        // "approve" or "return"
        [JsonPropertyName("decision")]
        public string? Decision { get; set; }

        // Optional on normal approve; required when the only Administrator self-closes (BR-9)
        [JsonPropertyName("closure_note")]
        public string? ClosureNote { get; set; }

        // Required when decision is "return" (BR-3)
        [JsonPropertyName("reason")]
        public string? Reason { get; set; }
    }

    // FR-013: response body for POST /api/incidents/{id}/closure-review
    public class ClosureReviewResponse
    {
        [JsonPropertyName("incident_id")]
        public int IncidentId { get; set; }

        [JsonPropertyName("status")]
        public string Status { get; set; } = "";

        // Only included when decision is "approve"
        [JsonPropertyName("closed_by")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? ClosedBy { get; set; }

        // Only included when decision is "approve"
        [JsonPropertyName("self_closed")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public bool? SelfClosed { get; set; }

        // FR-017 / US-8: expose unfinished checklist items to Administrators during closure review
        [JsonPropertyName("checklist")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ChecklistProgressDto? Checklist { get; set; }
    }
}
