using CyLog.Models;

// Added namespace CyLog.Services to match IncidentLifecycleService and IncidentHistoryService.
namespace CyLog.Services
{
    public interface IPhishingAnalyzer
    {
        // Analyzes an incident description and optional pasted email text without ever blocking submission (BR-7).
        PhishingAnalysisResult Analyze(
            string description,
            string? emailText
        );
    }
}
