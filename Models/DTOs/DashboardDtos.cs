using System.Text.Json.Serialization;

namespace CyLog.Models.DTOs;

public class DashboardSummaryResponse
{
    [JsonPropertyName("total")]
    public int Total { get; set; }

    [JsonPropertyName("by_status")]
    public Dictionary<string, int> ByStatus { get; set; } = new Dictionary<string, int>();

    [JsonPropertyName("by_type")]
    public Dictionary<string, int> ByType { get; set; } = new Dictionary<string, int>();

    [JsonPropertyName("by_severity")]
    public Dictionary<string, int> BySeverity { get; set; } = new Dictionary<string, int>();

    [JsonPropertyName("by_outcome")]
    public Dictionary<string, int> ByOutcome { get; set; } = new Dictionary<string, int>();
}
