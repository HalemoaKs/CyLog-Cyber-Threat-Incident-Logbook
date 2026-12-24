using System.Text.Json.Serialization;

namespace CyLog.Models.DTOs
{
    // FR-017: single checklist item returned by GET /api/incidents/{id}/checklist
    public class ChecklistItemDto
    {
        [JsonPropertyName("item_id")]
        public int ItemId { get; set; }

        [JsonPropertyName("step_text")]
        public string StepText { get; set; } = "";

        [JsonPropertyName("is_done")]
        public bool IsDone { get; set; }

        [JsonPropertyName("done_by")]
        public int? DoneBy { get; set; }

        [JsonPropertyName("done_at")]
        public string? DoneAt { get; set; }
    }

    // FR-017: progress summary included in checklist, incident detail, and closure review payloads
    public class ChecklistProgressDto
    {
        [JsonPropertyName("completed")]
        public int Completed { get; set; }

        [JsonPropertyName("total")]
        public int Total { get; set; }

        [JsonPropertyName("percent")]
        public int Percent { get; set; }

        [JsonPropertyName("incomplete_items")]
        public List<string> IncompleteItems { get; set; } = new();
    }

    // FR-017: response body for GET /api/incidents/{id}/checklist
    public class ChecklistResponse
    {
        [JsonPropertyName("incident_id")]
        public int IncidentId { get; set; }

        [JsonPropertyName("completed")]
        public int Completed { get; set; }

        [JsonPropertyName("total")]
        public int Total { get; set; }

        [JsonPropertyName("percent")]
        public int Percent { get; set; }

        [JsonPropertyName("items")]
        public List<ChecklistItemDto> Items { get; set; } = new();
    }

    // FR-017: request body for PATCH /api/incidents/{id}/checklist/{item_id}
    public class UpdateChecklistItemRequest
    {
        [JsonPropertyName("is_done")]
        public bool? IsDone { get; set; }
    }

    // FR-017: response body for PATCH /api/incidents/{id}/checklist/{item_id}
    public class UpdateChecklistItemResponse
    {
        [JsonPropertyName("item_id")]
        public int ItemId { get; set; }

        [JsonPropertyName("is_done")]
        public bool IsDone { get; set; }

        [JsonPropertyName("done_by")]
        public int? DoneBy { get; set; }

        [JsonPropertyName("done_at")]
        public string? DoneAt { get; set; }
    }
}
