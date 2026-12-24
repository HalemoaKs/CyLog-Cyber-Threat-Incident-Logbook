using System.Text.Json.Serialization;

namespace CyLog.Models.DTOs
{
    // FR-019: single severity target entry
    public class ResponseTargetDto
    {
        [JsonPropertyName("severity")]
        public string Severity { get; set; } = "";

        [JsonPropertyName("hours_to_start")]
        public int HoursToStart { get; set; }
    }

    // FR-019: response body for GET / PUT /api/settings/response-targets
    public class ResponseTargetsResponse
    {
        [JsonPropertyName("targets")]
        public List<ResponseTargetDto> Targets { get; set; } = new();
    }

    // FR-019: item in PUT /api/settings/response-targets request body
    public class ResponseTargetUpdateItem
    {
        [JsonPropertyName("severity")]
        public string? Severity { get; set; }

        [JsonPropertyName("hours_to_start")]
        public int? HoursToStart { get; set; }
    }

    // FR-019: request body for PUT /api/settings/response-targets
    public class UpdateResponseTargetsRequest
    {
        [JsonPropertyName("targets")]
        public List<ResponseTargetUpdateItem>? Targets { get; set; }
    }
}
