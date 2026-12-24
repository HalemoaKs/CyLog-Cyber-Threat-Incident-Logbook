using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CyLog.Models
{
    // FR-017: Checklist items copied from checklist_templates when a responder is assigned.
    [Table("incident_checklist")]
    public class ChecklistItem
    {
        [Key]
        [Column("item_id")]
        public int ItemId { get; set; }

        [Column("incident_id")]
        public int IncidentId { get; set; }

        [Required]
        [Column("step_text")]
        public string StepText { get; set; } = "";

        [Column("is_done")]
        public bool IsDone { get; set; } = false;

        [Column("done_by")]
        public int? DoneBy { get; set; }

        [Column("done_at")]
        public DateTime? DoneAt { get; set; }
    }
}
