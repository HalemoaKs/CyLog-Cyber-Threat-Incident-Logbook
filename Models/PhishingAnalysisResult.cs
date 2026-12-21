using System.Collections.Generic;

// Added namespace CyLog.Models so this class matches the rest of the project instead of living in the global namespace.
namespace CyLog.Models
{
    public class PhishingAnalysisResult
    {
        // Total rule-based phishing score (BR-7).
        public int Score { get; set; }

        // Mapped risk bucket: "Low", "Medium", or "High".
        public string RiskLevel { get; set; } = "Low";

        // True when RiskLevel is "Medium" or "High" (sets phishing_label to "Possible Phishing").
        public bool IsPossiblePhishing { get; set; }

        // List of indicator descriptions that were triggered during analysis.
        public List<string> Indicators { get; set; } = new();
    }
}
