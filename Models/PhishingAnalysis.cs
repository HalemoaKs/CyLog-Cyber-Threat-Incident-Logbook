using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CyLog.Models
{
    // Added [Table("phishing_analyses")] and snake_case [Column(...)] attributes
    // so the SQLite schema matches FSD Section 7 and the teammates' models.
    [Table("phishing_analyses")]
    public class PhishingAnalysis
    {
        // Primary key for the phishing_analyses table.
        [Key]
        [Column("analysis_id")]
        public int AnalysisId { get; set; }

        // Foreign key to users.user_id (who ran the analysis).
        [Required]
        [Column("analyzed_by")]
        public int AnalyzedBy { get; set; }

        // Trimmed email excerpt with sensitive data masked (FSD Section 7 & 9).
        [Required]
        [Column("email_excerpt")]
        public string EmailExcerpt { get; set; } = string.Empty;

        // "Low", "Medium", or "High".
        [Required]
        [Column("risk_level")]
        public string RiskLevel { get; set; } = "Low";

        // JSON array of flagged indicator names.
        [Required]
        [Column("indicators")]
        public string Indicators { get; set; } = "[]";

        // Nullable FK to incidents.incident_id (set when linked to a report or converted).
        [Column("incident_id")]
        public int? IncidentId { get; set; }

        // System-generated UTC timestamp.
        [Column("created_at")]
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
