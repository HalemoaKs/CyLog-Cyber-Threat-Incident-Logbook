using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CyLog.Models
{
    // partial so teammates can add helper properties/methods in their own file
    [Table("users")]
    public partial class User
    {
        [Key]
        [Column("user_id")]
        public int UserId { get; set; }

        [Column("full_name")]
        public string FullName { get; set; } = "";

        [Column("email")]
        public string Email { get; set; } = "";

        // "Reporter", "IT Staff" or "Administrator"
        [Column("role")]
        public string Role { get; set; } = "Reporter";

        [Column("is_active")]
        public bool IsActive { get; set; } = true;
    }
}
