using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CyLog.Models;

// FR-018: one in-app notification for one user about one incident
[Table("notifications")]
public class Notification
{
    [Key]
    [Column("notification_id")]
    public int NotificationId { get; set; }

    // the recipient
    [Column("user_id")]
    public int UserId { get; set; }

    [Column("incident_id")]
    public int IncidentId { get; set; }

    [Required]
    [Column("message")]
    public string Message { get; set; } = "";

    [Column("is_read")]
    public bool IsRead { get; set; }

    [Column("created_at")]
    public DateTime CreatedAt { get; set; }
}
