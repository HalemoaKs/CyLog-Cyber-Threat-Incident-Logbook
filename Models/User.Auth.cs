using System.ComponentModel.DataAnnotations.Schema;

namespace CyLog.Models
{
    // Authentication and lockout fields (FR-001, FR-002).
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
