using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;

namespace CyLog.Services;

public class IncidentHistoryService
{
    private readonly AppDbContext _db;

    public IncidentHistoryService(AppDbContext db)
    {
        _db = db;
    }

    // Adds a history row to the change tracker. It does NOT call SaveChanges,
    // so the caller's SaveChanges saves it together with the incident change.
    // changedBy = 0 (or less) means the system made the change.
    public void RecordHistory(int incidentId, int changedBy, string field, string? oldVal, string? newVal)
    {
        if (string.IsNullOrWhiteSpace(field))
        {
            throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "Field name is required.", "field_changed");
        }

        // nothing really changed, so no history row
        if (oldVal == newVal)
        {
            return;
        }

        var entry = new IncidentHistory();
        entry.IncidentId = incidentId;
        if (changedBy > 0)
        {
            entry.ChangedBy = changedBy;
        }
        else
        {
            entry.ChangedBy = null;
        }
        entry.FieldChanged = field;
        entry.OldValue = oldVal;
        entry.NewValue = newVal;
        entry.ChangedAt = DateTime.UtcNow;

        _db.IncidentHistories.Add(entry);
    }

    // Same as RecordHistory but saves right away (use when no other save follows)
    public void RecordHistoryAndSave(int incidentId, int changedBy, string field, string? oldVal, string? newVal)
    {
        RecordHistory(incidentId, changedBy, field, oldVal, newVal);
        _db.SaveChanges();
    }

    // GET api/incidents/{id}/history (IT Staff, Administrator)
    public HistoryListResponse GetHistory(User? user, int incidentId)
    {
        if (user == null)
        {
            throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "Please log in first.", null);
        }

        if (user.Role != "IT Staff" && user.Role != "Administrator")
        {
            throw new IncidentLifecycleException(403, "FORBIDDEN", "You do not have permission to view this page.", null);
        }

        bool exists = _db.Incidents.Any(i => i.IncidentId == incidentId);
        if (!exists)
        {
            throw new IncidentLifecycleException(404, "NOT_FOUND", "Incident not found.", null);
        }

        var rows = _db.IncidentHistories
            .Where(h => h.IncidentId == incidentId)
            .OrderBy(h => h.ChangedAt)
            .ThenBy(h => h.HistoryId)
            .ToList();

        var response = new HistoryListResponse();
        foreach (var row in rows)
        {
            var item = new HistoryItemDto();
            item.FieldChanged = row.FieldChanged;
            item.OldValue = row.OldValue;
            item.NewValue = row.NewValue;
            item.ChangedBy = row.ChangedBy;
            item.ChangedAt = IncidentLifecycleService.ToIso(row.ChangedAt);
            response.Items.Add(item);
        }

        return response;
    }
}
