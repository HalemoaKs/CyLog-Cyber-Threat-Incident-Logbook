using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;

namespace CyLog.Services;

public class DashboardService
{
    private static readonly string[] Statuses = { "Open", "Investigating", "Resolved", "Closed" };
    private static readonly string[] Types =
    {
        "Phishing", "Malware", "Unauthorized Access", "Data Loss or Leak",
        "Lost or Stolen Device", "Password Compromise", "Other"
    };
    private static readonly string[] Severities = { "Low", "Medium", "High", "Critical" };
    private static readonly string[] Outcomes = { "Fixed", "Mitigated", "Escalated", "Accepted Risk", "False Alarm", "Duplicate" };

    private readonly AppDbContext _db;

    public DashboardService(AppDbContext db)
    {
        _db = db;
    }

    // GET api/dashboard/summary (FR-012). IT Staff and Administrator only.
    // Counts every incident, including Closed, False Alarm and Duplicate (BR-13).
    public DashboardSummaryResponse GetSummary(User? user)
    {
        if (user == null)
        {
            throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "Please log in first.", null);
        }
        if (user.Role != "IT Staff" && user.Role != "Administrator")
        {
            throw new IncidentLifecycleException(403, "FORBIDDEN", "You do not have permission to view this page.", null);
        }

        var response = new DashboardSummaryResponse();
        response.Total = _db.Incidents.Count();

        // every allowed value starts at 0 so charts always show all categories
        response.ByStatus = NewCounts(Statuses);
        response.ByType = NewCounts(Types);
        response.BySeverity = NewCounts(Severities);
        response.ByOutcome = NewCounts(Outcomes);

        var statusRows = _db.Incidents
            .GroupBy(i => i.Status)
            .Select(g => new { Key = g.Key, Count = g.Count() })
            .ToList();
        foreach (var row in statusRows)
        {
            AddCount(response.ByStatus, row.Key, row.Count);
        }

        var typeRows = _db.Incidents
            .GroupBy(i => i.Type)
            .Select(g => new { Key = g.Key, Count = g.Count() })
            .ToList();
        foreach (var row in typeRows)
        {
            AddCount(response.ByType, row.Key, row.Count);
        }

        var severityRows = _db.Incidents
            .GroupBy(i => i.Severity)
            .Select(g => new { Key = g.Key, Count = g.Count() })
            .ToList();
        foreach (var row in severityRows)
        {
            AddCount(response.BySeverity, row.Key, row.Count);
        }

        // only incidents that have an outcome (resolved or closed ones)
        var outcomeRows = _db.Incidents
            .Where(i => i.ResolutionOutcome != null && i.ResolutionOutcome != "")
            .GroupBy(i => i.ResolutionOutcome)
            .Select(g => new { Key = g.Key, Count = g.Count() })
            .ToList();
        foreach (var row in outcomeRows)
        {
            AddCount(response.ByOutcome, row.Key, row.Count);
        }

        return response;
    }

    private static Dictionary<string, int> NewCounts(string[] keys)
    {
        var counts = new Dictionary<string, int>();
        foreach (string key in keys)
        {
            counts[key] = 0;
        }
        return counts;
    }

    // an unexpected value in the database is still counted, so totals stay correct
    private static void AddCount(Dictionary<string, int> counts, string? key, int count)
    {
        if (string.IsNullOrEmpty(key))
        {
            return;
        }
        if (counts.ContainsKey(key))
        {
            counts[key] = counts[key] + count;
        }
        else
        {
            counts[key] = count;
        }
    }
}
