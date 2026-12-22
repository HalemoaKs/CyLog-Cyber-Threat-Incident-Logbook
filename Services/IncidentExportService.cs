using System.Text;
using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;

namespace CyLog.Services;

public class IncidentExportService
{
    private const string Header =
        "incident_id,incident_date,type,severity,status,resolution_outcome,phishing_label,assigned_to,reported_by,resolution_summary";

    private readonly AppDbContext _db;
    private readonly IncidentListService _list;

    public IncidentExportService(AppDbContext db, IncidentListService list)
    {
        _db = db;
        _list = list;
    }

    // GET api/incidents/export (FR-009). IT Staff and Administrator only.
    // Uses the same filter query as the list (FR-008), so the rows always match the screen.
    // Paging is ignored: the CSV has every matching incident.
    public string BuildCsv(User? user, IncidentFilterQuery filter)
    {
        if (user == null)
        {
            throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "Please log in first.", null);
        }
        if (user.Role != "IT Staff" && user.Role != "Administrator")
        {
            throw new IncidentLifecycleException(403, "FORBIDDEN", "You do not have permission to view this page.", null);
        }

        // validates every filter (400 on a bad value) and returns the sorted query
        var rows = _list.BuildFilteredQuery(user, filter).ToList();

        // nothing to export: show a message, download nothing
        if (rows.Count == 0)
        {
            throw new IncidentLifecycleException(404, "NOT_FOUND", "No incidents match your filters.", null);
        }

        // user names for assigned_to and reported_by
        var userIds = new List<int>();
        foreach (var row in rows)
        {
            userIds.Add(row.ReportedBy);
            if (row.AssignedTo != null)
            {
                userIds.Add(row.AssignedTo.Value);
            }
        }
        var names = _db.Users
            .Where(u => userIds.Contains(u.UserId))
            .ToDictionary(u => u.UserId, u => u.FullName);

        var sb = new StringBuilder();
        sb.Append(Header);
        sb.Append("\r\n");

        foreach (var row in rows)
        {
            string assignedName = "";
            if (row.AssignedTo != null)
            {
                assignedName = NameOf(names, row.AssignedTo.Value);
            }
            string reportedName = NameOf(names, row.ReportedBy);

            string label = "None";
            if (!string.IsNullOrEmpty(row.PhishingLabel))
            {
                label = row.PhishingLabel;
            }

            var cells = new List<string>();
            cells.Add(CsvCell(row.IncidentId.ToString()));
            cells.Add(CsvCell(row.IncidentDate.ToString("yyyy-MM-dd")));
            cells.Add(CsvCell(row.Type));
            cells.Add(CsvCell(row.Severity));
            cells.Add(CsvCell(row.Status));
            cells.Add(CsvCell(row.ResolutionOutcome));
            cells.Add(CsvCell(label));
            cells.Add(CsvCell(assignedName));
            cells.Add(CsvCell(reportedName));
            cells.Add(CsvCell(row.ResolutionSummary));

            sb.Append(string.Join(",", cells));
            sb.Append("\r\n");
        }

        return sb.ToString();
    }

    // Makes one value safe for a CSV cell:
    // 1) values starting with = + - @ get an apostrophe so spreadsheets do not run them as formulas
    // 2) values with a comma, quote or line break are wrapped in quotes (quotes doubled)
    public static string CsvCell(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return "";
        }

        string text = value;
        char first = text[0];
        if (first == '=' || first == '+' || first == '-' || first == '@')
        {
            text = "'" + text;
        }

        if (text.Contains(',') || text.Contains('"') || text.Contains('\n') || text.Contains('\r'))
        {
            text = "\"" + text.Replace("\"", "\"\"") + "\"";
        }

        return text;
    }

    private static string NameOf(Dictionary<int, string> names, int userId)
    {
        if (names.ContainsKey(userId))
        {
            return names[userId];
        }
        return userId.ToString(); // user row missing, show the id instead
    }
}
