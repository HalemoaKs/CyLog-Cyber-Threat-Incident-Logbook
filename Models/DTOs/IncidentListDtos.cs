using System.Text.Json.Serialization;

namespace CyLog.Models.DTOs;

// Raw filter values from the query string. All strings so a bad value
// becomes our VALIDATION_ERROR JSON instead of a model-binding error.
public class IncidentFilterQuery
{
    public string? Type { get; set; }
    public string? Status { get; set; }
    public string? Severity { get; set; }
    public string? AssignedTo { get; set; }
    public string? DateFrom { get; set; }
    public string? DateTo { get; set; }
    public string? Sort { get; set; }
    public string? PhishingLabel { get; set; }
    public string? Overdue { get; set; }
    public string? ResolutionOutcome { get; set; }
    public string? Page { get; set; }
    public string? PageSize { get; set; }
}

public class FilteredIncidentItemDto
{
    [JsonPropertyName("incident_id")]
    public int IncidentId { get; set; }

    [JsonPropertyName("incident_date")]
    public string IncidentDate { get; set; } = "";

    [JsonPropertyName("type")]
    public string Type { get; set; } = "";

    [JsonPropertyName("severity")]
    public string Severity { get; set; } = "";

    [JsonPropertyName("status")]
    public string Status { get; set; } = "";

    [JsonPropertyName("assigned_to")]
    public int? AssignedTo { get; set; }

    [JsonPropertyName("phishing_label")]
    public string PhishingLabel { get; set; } = "None";

    [JsonPropertyName("resolution_outcome")]
    public string? ResolutionOutcome { get; set; }

    [JsonPropertyName("respond_by")]
    public string? RespondBy { get; set; }

    [JsonPropertyName("is_overdue")]
    public bool IsOverdue { get; set; }
}

public class FilteredIncidentListResponse
{
    [JsonPropertyName("page")]
    public int Page { get; set; }

    [JsonPropertyName("page_size")]
    public int PageSize { get; set; }

    [JsonPropertyName("total")]
    public int Total { get; set; }

    [JsonPropertyName("items")]
    public List<FilteredIncidentItemDto> Items { get; set; } = new List<FilteredIncidentItemDto>();
}
