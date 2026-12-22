using System.Text.Json.Serialization;

namespace CyLog.Models.DTOs;

public class NotificationItemDto
{
    [JsonPropertyName("notification_id")]
    public int NotificationId { get; set; }

    [JsonPropertyName("incident_id")]
    public int IncidentId { get; set; }

    [JsonPropertyName("message")]
    public string Message { get; set; } = "";

    [JsonPropertyName("is_read")]
    public bool IsRead { get; set; }

    [JsonPropertyName("created_at")]
    public string CreatedAt { get; set; } = "";
}

public class NotificationListResponse
{
    [JsonPropertyName("page")]
    public int Page { get; set; }

    [JsonPropertyName("page_size")]
    public int PageSize { get; set; }

    [JsonPropertyName("total")]
    public int Total { get; set; }

    // all unread notifications of the user (for the bell icon), whatever the filter
    [JsonPropertyName("unread_count")]
    public int UnreadCount { get; set; }

    [JsonPropertyName("items")]
    public List<NotificationItemDto> Items { get; set; } = new List<NotificationItemDto>();
}

public class NotificationReadResponse
{
    [JsonPropertyName("notification_id")]
    public int NotificationId { get; set; }

    [JsonPropertyName("is_read")]
    public bool IsRead { get; set; }
}
