using System.ComponentModel.DataAnnotations.Schema;

namespace CyLog.Models
{
    // FR-003 report creation time.
    public partial class Incident
    {
        [Column("created_at")]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
