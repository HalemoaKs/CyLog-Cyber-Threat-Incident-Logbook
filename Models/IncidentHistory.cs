using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CyLog.Models;

// FR-007: one row per change to an incident. Rows are never edited or deleted.
[Table("incident_history")]
public class IncidentHistory
{
    [Key]
    [Column("history_id")]
    public int HistoryId { get; set; }

    [Column("incident_id")]
    public int IncidentId { get; set; }

    // null = the system made the change (example: BR-11 automatic return)
    [Column("changed_by")]
    public int? ChangedBy { get; set; }

    [Required]
    [Column("field_changed")]
    public string FieldChanged { get; set; } = "";

    [Column("old_value")]
    public string? OldValue { get; set; }

    [Column("new_value")]
    public string? NewValue { get; set; }

    [Column("changed_at")]
    public DateTime ChangedAt { get; set; }
}
