using System.Text.Json.Serialization;

namespace CyLog.Models.DTOs
{
    // ---------- FR-001: POST /api/auth/register ----------
    public class RegisterRequest
    {
        [JsonPropertyName("full_name")]
        public string? FullName { get; set; }

        [JsonPropertyName("email")]
        public string? Email { get; set; }

        [JsonPropertyName("password")]
        public string? Password { get; set; }
    }

    public class RegisterResponse
    {
        [JsonPropertyName("user_id")]
        public int UserId { get; set; }

        [JsonPropertyName("full_name")]
        public string FullName { get; set; } = "";

        [JsonPropertyName("email")]
        public string Email { get; set; } = "";

        [JsonPropertyName("role")]
        public string Role { get; set; } = "";
    }

    // ---------- FR-001: POST /api/auth/login ----------
    public class LoginRequest
    {
        [JsonPropertyName("email")]
        public string? Email { get; set; }

        [JsonPropertyName("password")]
        public string? Password { get; set; }
    }

    public class LoginResponse
    {
        [JsonPropertyName("user_id")]
        public int UserId { get; set; }

        [JsonPropertyName("full_name")]
        public string FullName { get; set; } = "";

        [JsonPropertyName("role")]
        public string Role { get; set; } = "";
    }

    // ---------- FR-001: POST /api/auth/logout ----------
    public class LogoutResponse
    {
        [JsonPropertyName("logged_out")]
        public bool LoggedOut { get; set; }
    }

    // ---------- FR-002: GET /api/auth/me ----------
    public class CurrentUserResponse
    {
        [JsonPropertyName("user_id")]
        public int UserId { get; set; }

        [JsonPropertyName("full_name")]
        public string FullName { get; set; } = "";

        [JsonPropertyName("email")]
        public string Email { get; set; } = "";

        [JsonPropertyName("role")]
        public string Role { get; set; } = "";

        [JsonPropertyName("is_active")]
        public bool IsActive { get; set; }
    }

    // ---------- FR-002: GET /api/users & PATCH /api/users/{id} ----------
    public class UserItemDto
    {
        [JsonPropertyName("user_id")]
        public int UserId { get; set; }

        [JsonPropertyName("full_name")]
        public string FullName { get; set; } = "";

        [JsonPropertyName("email")]
        public string Email { get; set; } = "";

        [JsonPropertyName("role")]
        public string Role { get; set; } = "";

        [JsonPropertyName("is_active")]
        public bool IsActive { get; set; }
    }

    public class UserListResponse
    {
        [JsonPropertyName("items")]
        public List<UserItemDto> Items { get; set; } = new List<UserItemDto>();
    }

    public class UpdateUserRequest
    {
        [JsonPropertyName("role")]
        public string? Role { get; set; }

        [JsonPropertyName("is_active")]
        public bool? IsActive { get; set; }
    }

    public class UpdateUserResponse
    {
        [JsonPropertyName("user_id")]
        public int UserId { get; set; }

        [JsonPropertyName("full_name")]
        public string FullName { get; set; } = "";

        [JsonPropertyName("email")]
        public string Email { get; set; } = "";

        [JsonPropertyName("role")]
        public string Role { get; set; } = "";

        [JsonPropertyName("is_active")]
        public bool IsActive { get; set; }

        // populated when deactivating a responder who still has open/active incidents (FSD Section 8)
        [JsonPropertyName("unassigned_responder_incident_ids")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public List<int>? UnassignedResponderIncidentIds { get; set; }
    }
}
