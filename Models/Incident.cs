using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace CyLog.Models
{
    [Table("incidents")]
    public partial class Incident
    {
        [Key]
        [Column("incident_id")]
        public int IncidentId { get; set; }

        // Report details (FR-003)
        [Column("incident_date")]
        public DateTime IncidentDate { get; set; }

        [Column("description")]
        public string Description { get; set; } = "";

        [Column("type")]
        public string Type { get; set; } = "";

        [Column("severity")]
        public string Severity { get; set; } = "";

        [Column("reported_by")]
        public int ReportedBy { get; set; }

        // Assignment, status and resolution (FR-004 to FR-006)
        [Column("assigned_to")]
        public int? AssignedTo { get; set; }

        // Open, Investigating, Resolved, Closed
        [Column("status")]
        public string Status { get; set; } = "Open";

        // Fixed, Mitigated, Escalated, Accepted Risk, False Alarm, Duplicate
        [Column("resolution_outcome")]
        public string? ResolutionOutcome { get; set; }

        [Column("resolution_summary")]
        public string? ResolutionSummary { get; set; }

        [Column("action_taken")]
        public string? ActionTaken { get; set; }

        [Column("root_cause")]
        public string? RootCause { get; set; }

        // required when outcome is Escalated
        [Column("escalated_to")]
        public string? EscalatedTo { get; set; }

        // required when outcome is Duplicate
        [Column("duplicate_of")]
        public int? DuplicateOf { get; set; }

        // AppDbContext sets this on every save
        [Column("updated_at")]
        public DateTime UpdatedAt { get; set; }

        [Column("email_text")]
        public string? EmailText { get; set; }

        [Column("phishing_label")]
        public string? PhishingLabel { get; set; }

        [Column("phishing_review")]
        public string? PhishingReview { get; set; }

        [Column("reporter_feedback")]
        public string? ReporterFeedback { get; set; }

        [Column("closed_by")]
        public int? ClosedBy { get; set; }

        [Column("closure_note")]
        public string? ClosureNote { get; set; }

        [Column("respond_by")]
        public DateTime? RespondBy { get; set; }

        [Column("closed_at")]
        public DateTime? ClosedAt { get; set; }
    }
}
