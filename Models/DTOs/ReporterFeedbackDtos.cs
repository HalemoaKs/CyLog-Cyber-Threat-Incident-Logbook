using System.Text.Json.Serialization;

namespace CyLog.Models.DTOs
{
    // FR-014: request body for POST /api/incidents/{id}/feedback
    public class ReporterFeedbackRequest
    {
        // "Fixed" or "Not fixed" (optional only for False Alarm, Duplicate, Accepted Risk when commenting)
        [JsonPropertyName("answer")]
        public string? Answer { get; set; }

        // Optional comment; saved to incident_notes when provided (BR-11)
        [JsonPropertyName("comment")]
        public string? Comment { get; set; }
    }

    // FR-014: response body for POST /api/incidents/{id}/feedback
    public class ReporterFeedbackResponse
    {
        [JsonPropertyName("incident_id")]
        public int IncidentId { get; set; }

        [JsonPropertyName("reporter_feedback")]
        public string ReporterFeedback { get; set; } = "";
    }
}
