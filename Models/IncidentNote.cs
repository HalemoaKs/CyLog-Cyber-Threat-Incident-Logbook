using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CyLog.Models
{
    // FR-016: Immutable investigation notes attached to an incident (FSD Section 7: incident_notes).
    [Table("incident_notes")]
    public class IncidentNote
    {
        [Key]
        [Column("note_id")]
        public int NoteId { get; set; }

        [Required]
        [Column("incident_id")]
        public int IncidentId { get; set; }

        [Required]
        [Column("author_id")]
        public int AuthorId { get; set; }

        // Required; cannot be edited or deleted after saving (enforced in AppDbContext).
        [Required]
        [Column("note_text")]
        public string NoteText { get; set; } = string.Empty;

        [Column("created_at")]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
