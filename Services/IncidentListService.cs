using System.Globalization;
using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;

namespace CyLog.Services;

public class IncidentListService
{
    private static readonly string[] Types =
    {
        "Phishing", "Malware", "Unauthorized Access", "Data Loss or Leak",
        "Lost or Stolen Device", "Password Compromise", "Other"
    };
    private static readonly string[] Statuses = { "Open", "Investigating", "Resolved", "Closed" };
    private static readonly string[] Severities = { "Low", "Medium", "High", "Critical" };
    private static readonly string[] Outcomes = { "Fixed", "Mitigated", "Escalated", "Accepted Risk", "False Alarm", "Duplicate" };
    private static readonly string[] Labels = { "None", "Possible Phishing" };
    private static readonly string[] Sorts = { "newest", "severity_desc" };

    private readonly AppDbContext _db;
    private readonly ResponseTargetCalculator _targetCalculator;
    private readonly NotificationService? _notifications;

    public IncidentListService(
        AppDbContext db,
        ResponseTargetCalculator? targetCalculator = null,
        NotificationService? notifications = null)
    {
        _db = db;
        _targetCalculator = targetCalculator ?? new ResponseTargetCalculator(db);
        _notifications = notifications;
    }

    // GET api/incidents (FR-008)
    public FilteredIncidentListResponse GetIncidents(User? user, IncidentFilterQuery filter)
    {
        // checks login, role and every filter; returns the sorted query
        var query = BuildFilteredQuery(user, filter);

        int page = 1;
        int pageSize = 20;

        if (!IsEmpty(filter.Page))
        {
            if (!int.TryParse(filter.Page, out page) || page < 1)
            {
                throw Bad("page must be a whole number of 1 or more.", "page");
            }
        }
        if (!IsEmpty(filter.PageSize))
        {
            if (!int.TryParse(filter.PageSize, out pageSize) || pageSize < 1)
            {
                throw Bad("page_size must be a whole number of 1 or more.", "page_size");
            }
            if (pageSize > 100)
            {
                pageSize = 100; // maximum page size
            }
        }

        int total = query.Count();
        var rows = query.Skip((page - 1) * pageSize).Take(pageSize).ToList();

        var response = new FilteredIncidentListResponse();
        response.Page = page;
        response.PageSize = pageSize;
        response.Total = total;

        DateTime now = DateTime.UtcNow;
        if (_notifications != null)
        {
            _targetCalculator.NotifyOverdueIncidents(_notifications, now);
        }

        foreach (var row in rows)
        {
            var item = new FilteredIncidentItemDto();
            item.IncidentId = row.IncidentId;
            item.IncidentDate = row.IncidentDate.ToString("yyyy-MM-dd");
            item.Type = row.Type;
            item.Severity = row.Severity;
            item.Status = row.Status;
            item.AssignedTo = row.AssignedTo;
            if (string.IsNullOrEmpty(row.PhishingLabel))
            {
                item.PhishingLabel = "None";
            }
            else
            {
                item.PhishingLabel = row.PhishingLabel;
            }
            item.ResolutionOutcome = row.ResolutionOutcome;
            item.RespondBy = row.RespondBy.HasValue ? IncidentLifecycleService.ToIso(row.RespondBy.Value) : null;
            item.IsOverdue = ResponseTargetCalculator.IsOverdue(row, now);
            response.Items.Add(item);
        }

        return response;
    }

    // Shared filter query. FR-009 (CSV export) should call this too,
    // so the CSV always has the same rows as the screen. No paging here.
    public IQueryable<Incident> BuildFilteredQuery(User? user, IncidentFilterQuery filter)
    {
        if (user == null)
        {
            throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "Please log in first.", null);
        }
        if (user.Role != "Reporter" && user.Role != "IT Staff" && user.Role != "Administrator")
        {
            throw new IncidentLifecycleException(403, "FORBIDDEN", "You do not have permission to view this page.", null);
        }

        var query = _db.Incidents.AsQueryable();

        // Reporters see only their own incidents
        if (user.Role == "Reporter")
        {
            int myId = user.UserId;
            query = query.Where(i => i.ReportedBy == myId);
        }

        if (!IsEmpty(filter.Type))
        {
            string type = Canon(filter.Type!, Types, "type");
            query = query.Where(i => i.Type == type);
        }

        if (!IsEmpty(filter.Status))
        {
            string status = Canon(filter.Status!, Statuses, "status");
            query = query.Where(i => i.Status == status);
        }

        if (!IsEmpty(filter.Severity))
        {
            string severity = Canon(filter.Severity!, Severities, "severity");
            query = query.Where(i => i.Severity == severity);
        }

        if (!IsEmpty(filter.ResolutionOutcome))
        {
            string outcome = Canon(filter.ResolutionOutcome!, Outcomes, "resolution_outcome");
            query = query.Where(i => i.ResolutionOutcome == outcome);
        }

        if (!IsEmpty(filter.PhishingLabel))
        {
            string label = Canon(filter.PhishingLabel!, Labels, "phishing_label");
            if (label == "None")
            {
                query = query.Where(i => i.PhishingLabel == null || i.PhishingLabel == "" || i.PhishingLabel == "None");
            }
            else
            {
                query = query.Where(i => i.PhishingLabel == label);
            }
        }

        if (!IsEmpty(filter.AssignedTo))
        {
            if (!int.TryParse(filter.AssignedTo, out int assignedTo))
            {
                throw Bad("assigned_to must be a user ID number.", "assigned_to");
            }
            query = query.Where(i => i.AssignedTo == assignedTo);
        }

        // date range, both ends inclusive
        DateTime? dateFrom = null;
        DateTime? dateTo = null;
        if (!IsEmpty(filter.DateFrom))
        {
            dateFrom = ParseDate(filter.DateFrom!, "date_from");
        }
        if (!IsEmpty(filter.DateTo))
        {
            dateTo = ParseDate(filter.DateTo!, "date_to");
        }
        if (dateFrom != null && dateTo != null && dateFrom.Value > dateTo.Value)
        {
            throw Bad("date_from cannot be after date_to.", "date_from");
        }
        if (dateFrom != null)
        {
            DateTime from = dateFrom.Value;
            query = query.Where(i => i.IncidentDate >= from);
        }
        if (dateTo != null)
        {
            DateTime toNextDay = dateTo.Value.AddDays(1);
            query = query.Where(i => i.IncidentDate < toNextDay);
        }

        // Overdue = still Open and past its response time (RespondBy is set by FR-019)
        if (!IsEmpty(filter.Overdue))
        {
            string overdueText = filter.Overdue!.Trim().ToLower();
            DateTime now = DateTime.UtcNow;
            if (overdueText == "true")
            {
                query = query.Where(i => i.Status == "Open" && i.RespondBy != null && i.RespondBy < now);
            }
            else if (overdueText == "false")
            {
                query = query.Where(i => !(i.Status == "Open" && i.RespondBy != null && i.RespondBy < now));
            }
            else
            {
                throw Bad("overdue must be true or false.", "overdue");
            }
        }

        // Sort. BR-2: IT Staff and Administrators get Critical/High on top by default.
        // Reporters get newest first by default. An explicit sort wins.
        string sort;
        if (IsEmpty(filter.Sort))
        {
            if (user.Role == "Reporter")
            {
                sort = "newest";
            }
            else
            {
                sort = "severity_desc";
            }
        }
        else
        {
            sort = Canon(filter.Sort!, Sorts, "sort");
        }

        IQueryable<Incident> sorted;
        if (sort == "severity_desc")
        {
            sorted = query
                .OrderByDescending(i => i.Severity == "Critical" ? 4 : i.Severity == "High" ? 3 : i.Severity == "Medium" ? 2 : 1)
                .ThenByDescending(i => i.IncidentDate)
                .ThenByDescending(i => i.IncidentId);
        }
        else
        {
            sorted = query
                .OrderByDescending(i => i.IncidentDate)
                .ThenByDescending(i => i.IncidentId);
        }

        return sorted;
    }

    // ---------- small helpers ----------

    private static bool IsEmpty(string? value)
    {
        return string.IsNullOrWhiteSpace(value);
    }

    // finds the allowed value ignoring upper/lower case, or throws 400
    private static string Canon(string value, string[] allowed, string field)
    {
        string text = value.Trim();
        foreach (string option in allowed)
        {
            if (string.Equals(option, text, StringComparison.OrdinalIgnoreCase))
            {
                return option;
            }
        }
        throw Bad("Invalid " + field + ". Allowed: " + string.Join(", ", allowed) + ".", field);
    }

    private static DateTime ParseDate(string value, string field)
    {
        if (!DateTime.TryParseExact(value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date))
        {
            throw Bad(field + " must be a date like 2026-10-01.", field);
        }
        return DateTime.SpecifyKind(date, DateTimeKind.Utc);
    }

    private static IncidentLifecycleException Bad(string message, string field)
    {
        return new IncidentLifecycleException(400, "VALIDATION_ERROR", message, field);
    }
}
