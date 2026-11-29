public class PhishingAnalysisResult {
    public int Score { get; set; }
    public string RiskLevel { get; set; } = "Low";
    public bool IsPossiblePhishing { get; set; }
    public List<string> Indicators { get; set; } = new();
}