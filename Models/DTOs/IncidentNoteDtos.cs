using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace CyLog.Models.DTOs
{
    // FR-016: request body for POST /api/incidents/{id}/notes
    public class CreateNoteRequest
    {
        [JsonPropertyName("note_text")]
        public string? NoteText { get; set; }
    }

    // FR-016: response body for POST /api/incidents/{id}/notes (201 Created)
    public class CreateNoteResponse
    {
        [JsonPropertyName("note_id")]
        public int NoteId { get; set; }

        [JsonPropertyName("author_id")]
        public int AuthorId { get; set; }

        [JsonPropertyName("created_at")]
        public string CreatedAt { get; set; } = "";
    }

    // FR-016: single item in GET /api/incidents/{id}/notes timeline
    public class NoteItemDto
    {
        [JsonPropertyName("note_id")]
        public int NoteId { get; set; }

        [JsonPropertyName("author_id")]
        public int AuthorId { get; set; }

        [JsonPropertyName("author_name")]
        public string AuthorName { get; set; } = "";

        [JsonPropertyName("note_text")]
        public string NoteText { get; set; } = "";

        [JsonPropertyName("created_at")]
        public string CreatedAt { get; set; } = "";
    }

    // FR-016: response body for GET /api/incidents/{id}/notes
    public class NoteListResponse
    {
        [JsonPropertyName("items")]
        public List<NoteItemDto> Items { get; set; } = new();
    }
}
