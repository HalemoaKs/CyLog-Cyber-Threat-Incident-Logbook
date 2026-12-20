using System.Text.Json.Serialization;

namespace CyLog.Models.DTOs;

public class HistoryItemDto
{
    [JsonPropertyName("field_changed")]
    public string FieldChanged { get; set; } = "";

    [JsonPropertyName("old_value")]
    public string? OldValue { get; set; }

    [JsonPropertyName("new_value")]
    public string? NewValue { get; set; }

    // null = changed by the system
    [JsonPropertyName("changed_by")]
    public int? ChangedBy { get; set; }

    [JsonPropertyName("changed_at")]
    public string ChangedAt { get; set; } = "";
}

public class HistoryListResponse
{
    [JsonPropertyName("items")]
    public List<HistoryItemDto> Items { get; set; } = new List<HistoryItemDto>();
}
