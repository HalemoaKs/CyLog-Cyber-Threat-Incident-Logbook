
using System;
using System.ComponentModel.DataAnnotations;

namespace CyLog.Models
{
    public class PhishingAnalysis
    {
        [Key]
        public int AnalysisId { get; set; }

        [Required]
        public int AnalyzedBy { get; set; }

        [Required]
        public string EmailExcerpt { get; set; } = string.Empty;

        [Required]
        public string RiskLevel { get; set; } = "Low";

        [Required]
        public string Indicators { get; set; } = "[]";

        public int? IncidentId { get; set; }

        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
