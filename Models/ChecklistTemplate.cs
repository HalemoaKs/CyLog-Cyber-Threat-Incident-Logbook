using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CyLog.Models
{
    // FR-017: Default response checklist steps per BR-1 incident type.
    [Table("checklist_templates")]
    public class ChecklistTemplate
    {
        [Key]
        [Column("template_id")]
        public int TemplateId { get; set; }

        [Required]
        [Column("incident_type")]
        public string IncidentType { get; set; } = "";

        [Column("step_order")]
        public int StepOrder { get; set; }

        [Required]
        [Column("step_text")]
        public string StepText { get; set; } = "";
    }
}
