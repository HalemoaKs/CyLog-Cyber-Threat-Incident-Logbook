public interface IPhishingAnalyzer
{
    PhishingAnalysisResult Analyze(
        string description,
        string? emailText
    );
}