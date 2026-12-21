using System.ComponentModel.DataAnnotations.Schema;

namespace CyLog.Models
{
    // FR-003 column added via partial class so Models/Incident.cs stays untouched
    public partial class Incident
    {
        [Column("created_at")]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
