using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;

namespace CyLog.Services
{
    // FR-017: Response checklist per incident type (US-8).
    public class ChecklistService
    {
        private readonly AppDbContext _db;
        private readonly NotificationService _notifications;
        private readonly IncidentHistoryService _history;

        public ChecklistService(AppDbContext db, IncidentHistoryService history, NotificationService notifications)
        {
            _db = db;
            _notifications = notifications;
            _history = history;
        }

        // Called by IncidentLifecycleService.AssignResponder (FR-004).
        // Copies template steps for incidentType into incident_checklist if none exist yet.
        public void InitializeChecklistForIncident(int incidentId, string incidentType)
        {
            bool alreadyInitialized = _db.ChecklistItems.Any(c => c.IncidentId == incidentId);
            if (alreadyInitialized)
            {
                return;
            }

            List<ChecklistTemplate> templates = _db.ChecklistTemplates
                .Where(t => t.IncidentType == incidentType)
                .OrderBy(t => t.StepOrder)
                .ToList();

            if (templates.Count == 0)
            {
                return;
            }

            foreach (ChecklistTemplate template in templates)
            {
                _db.ChecklistItems.Add(new ChecklistItem
                {
                    IncidentId = incidentId,
                    StepText = template.StepText,
                    IsDone = false,
                    DoneBy = null,
                    DoneAt = null
                });
            }

        }

        // GET /api/incidents/{id}/checklist (IT Staff, Administrator; 403 for Reporter)
        public ChecklistResponse GetChecklist(int incidentId, User? currentUser)
        {
            if (currentUser == null)
            {
                throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "You must be logged in.");
            }

            if (currentUser.Role != "IT Staff" && currentUser.Role != "Administrator")
            {
                throw new IncidentLifecycleException(403, "FORBIDDEN", "You do not have permission to view this page.");
            }

            bool exists = _db.Incidents.Any(i => i.IncidentId == incidentId);
            if (!exists)
            {
                throw new IncidentLifecycleException(404, "NOT_FOUND", "Incident not found.");
            }

            List<ChecklistItem> rows = _db.ChecklistItems
                .Where(c => c.IncidentId == incidentId)
                .OrderBy(c => c.ItemId)
                .ToList();

            int completed = rows.Count(r => r.IsDone);
            int total = rows.Count;
            int percent = total == 0 ? 0 : (int)Math.Round(completed * 100.0 / total);

            return new ChecklistResponse
            {
                IncidentId = incidentId,
                Completed = completed,
                Total = total,
                Percent = percent,
                Items = rows.Select(r => new ChecklistItemDto
                {
                    ItemId = r.ItemId,
                    StepText = r.StepText,
                    IsDone = r.IsDone,
                    DoneBy = r.DoneBy,
                    DoneAt = r.DoneAt.HasValue ? IncidentLifecycleService.ToIso(r.DoneAt.Value) : null
                }).ToList()
            };
        }

        // PATCH /api/incidents/{id}/checklist/{item_id}
        // Access: Assigned responder or Administrator; 403 for unassigned IT Staff or Reporter.
        public UpdateChecklistItemResponse UpdateChecklistItem(
            int incidentId,
            int itemId,
            UpdateChecklistItemRequest? request,
            User? currentUser,
            DateTime? nowUtc = null)
        {
            if (currentUser == null)
            {
                throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "You must be logged in.");
            }

            Incident? incident = _db.Incidents.FirstOrDefault(i => i.IncidentId == incidentId);
            if (incident == null)
            {
                throw new IncidentLifecycleException(404, "NOT_FOUND", "Incident not found.");
            }

            if (currentUser.Role != "Administrator" && (currentUser.Role != "IT Staff" || incident.AssignedTo != currentUser.UserId))
            {
                throw new IncidentLifecycleException(403, "FORBIDDEN", "Only the assigned responder or an Administrator can update the checklist.");
            }

            // BR-5: Closed incidents are read-only.
            if (incident.Status == "Closed")
            {
                throw new IncidentLifecycleException(403, "FORBIDDEN", "Closed incidents are read-only.");
            }

            ChecklistItem? item = _db.ChecklistItems
                .FirstOrDefault(c => c.ItemId == itemId && c.IncidentId == incidentId);
            if (item == null)
            {
                throw new IncidentLifecycleException(404, "NOT_FOUND", "Checklist item not found.");
            }

            if (request == null || request.IsDone == null)
            {
                throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "Specify whether the checklist step is done.", "is_done");
            }

            bool oldDone = item.IsDone;
            bool newDone = request.IsDone.Value;
            DateTime now = nowUtc ?? DateTime.UtcNow;

            if (newDone && !oldDone)
            {
                item.IsDone = true;
                item.DoneBy = currentUser.UserId;
                item.DoneAt = now;
            }
            else if (!newDone)
            {
                item.IsDone = false;
                item.DoneBy = null;
                item.DoneAt = null;
            }

            if (oldDone != newDone)
            {
                if (incident.AssignedTo.HasValue && incident.AssignedTo != currentUser.UserId)
                    _notifications.NotifyUser(incident.AssignedTo.Value, incidentId, $"Checklist updated for incident #{incidentId}.");
                else
                    _notifications.NotifyAdministrators(incidentId, $"Checklist updated for incident #{incidentId}.");
                _history.RecordHistory(
                    incidentId,
                    currentUser.UserId,
                    "checklist_item",
                    $"{item.ItemId}:{(oldDone ? "done" : "pending")}",
                    $"{item.ItemId}:{(newDone ? "done" : "pending")}");
            }

            _db.SaveChanges();

            return new UpdateChecklistItemResponse
            {
                ItemId = item.ItemId,
                IsDone = item.IsDone,
                DoneBy = item.DoneBy,
                DoneAt = item.DoneAt.HasValue ? IncidentLifecycleService.ToIso(item.DoneAt.Value) : null
            };
        }

        // Helper for IncidentService.GetIncidentById and ClosureService.ReviewClosure.
        public ChecklistProgressDto GetChecklistSummary(int incidentId)
        {
            List<ChecklistItem> rows = _db.ChecklistItems
                .Where(c => c.IncidentId == incidentId)
                .OrderBy(c => c.ItemId)
                .ToList();

            int completed = rows.Count(r => r.IsDone);
            int total = rows.Count;
            int percent = total == 0 ? 0 : (int)Math.Round(completed * 100.0 / total);

            return new ChecklistProgressDto
            {
                Completed = completed,
                Total = total,
                Percent = percent,
                IncompleteItems = rows.Where(r => !r.IsDone).Select(r => r.StepText).ToList()
            };
        }
    }
}
