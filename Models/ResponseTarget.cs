using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CyLog.Models
{
    // FR-019: Configurable response target hours per severity (BR-12 defaults).
    [Table("response_targets")]
    public class ResponseTarget
    {
        [Key]
        [Column("severity")]
        public string Severity { get; set; } = "";

        [Column("hours_to_start")]
        public int HoursToStart { get; set; }
    }
}
