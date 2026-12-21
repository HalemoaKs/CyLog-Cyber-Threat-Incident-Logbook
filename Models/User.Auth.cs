using System.ComponentModel.DataAnnotations.Schema;

namespace CyLog.Models
{
    // FR-001/002 columns added via partial class so Models/User.cs stays untouched
    public partial class User
    {
        [Column("password_hash")]
        public string PasswordHash { get; set; } = "";

        [Column("failed_login_attempts")]
        public int FailedLoginAttempts { get; set; } = 0;

        [Column("first_failed_login_at")]
        public DateTime? FirstFailedLoginAt { get; set; }

        [Column("lockout_until")]
        public DateTime? LockoutUntil { get; set; }
    }
}
