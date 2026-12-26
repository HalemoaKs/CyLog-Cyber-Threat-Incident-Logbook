using Microsoft.EntityFrameworkCore;
using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;

namespace CyLog.Services
{
    // FR-019: Response target calculation, settings management, overdue evaluation, and idempotent overdue notifications.
    public class ResponseTargetCalculator
    {
        private static readonly string[] Severities = { "Critical", "High", "Medium", "Low" };

        private static readonly Dictionary<string, int> DefaultHours = new(StringComparer.OrdinalIgnoreCase)
        {
            ["Critical"] = 1,
            ["High"] = 4,
            ["Medium"] = 24,
            ["Low"] = 72
        };

        private readonly AppDbContext _db;

        public ResponseTargetCalculator(AppDbContext db)
        {
            _db = db;
        }

        // Calculates respond_by from created_at + configured target hours for severity (BR-12 defaults if missing).
        public DateTime CalculateRespondBy(DateTime createdAtUtc, string severity)
        {
            int hours = GetHoursForSeverity(severity);
            DateTime utc = DateTime.SpecifyKind(createdAtUtc, DateTimeKind.Utc);
            return utc.AddHours(hours);
        }

        public int GetHoursForSeverity(string severity)
        {
            ResponseTarget? target = _db.ResponseTargets
                .FirstOrDefault(t => t.Severity == severity);

            if (target != null && target.HoursToStart > 0)
            {
                return target.HoursToStart;
            }

            if (DefaultHours.TryGetValue(severity, out int fallback))
            {
                return fallback;
            }

            return DefaultHours["Medium"];
        }

        // An incident is Overdue when work has not started (status == "Open") and now > respond_by.
        public static bool IsOverdue(Incident incident, DateTime? nowUtc = null)
        {
            if (incident.Status != "Open" || !incident.RespondBy.HasValue)
            {
                return false;
            }

            DateTime now = nowUtc ?? DateTime.UtcNow;
            return now > incident.RespondBy.Value;
        }

        // GET /api/settings/response-targets (IT Staff, Administrator)
        public ResponseTargetsResponse GetTargets(User? currentUser)
        {
            if (currentUser == null)
            {
                throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "You must be logged in.");
            }

            if (currentUser.Role != "IT Staff" && currentUser.Role != "Administrator")
            {
                throw new IncidentLifecycleException(403, "FORBIDDEN", "You do not have permission to view this page.");
            }

            return BuildResponse();
        }

        // PUT /api/settings/response-targets (Administrator only)
        public ResponseTargetsResponse UpdateTargets(UpdateResponseTargetsRequest? request, User? currentUser)
        {
            if (currentUser == null)
            {
                throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "You must be logged in.");
            }

            if (currentUser.Role != "Administrator")
            {
                throw new IncidentLifecycleException(403, "FORBIDDEN", "Only an Administrator can update response targets.");
            }

            if (request == null || request.Targets == null || request.Targets.Count == 0)
            {
                throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "Provide positive hour targets for Low, Medium, High, and Critical.", "targets");
            }

            var validated = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (ResponseTargetUpdateItem item in request.Targets)
            {
                string rawSeverity = (item.Severity ?? "").Trim();
                string? canonical = Severities.FirstOrDefault(s => s.Equals(rawSeverity, StringComparison.OrdinalIgnoreCase));
                if (canonical == null)
                {
                    throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "Severity must be Low, Medium, High, or Critical.", "severity");
                }

                if (validated.ContainsKey(canonical))
                {
                    throw new IncidentLifecycleException(400, "VALIDATION_ERROR", $"Duplicate severity entry: {canonical}.", "targets");
                }

                if (item.HoursToStart == null || item.HoursToStart.Value <= 0)
                {
                    throw new IncidentLifecycleException(400, "VALIDATION_ERROR", $"Hours to start for {canonical} must be a positive whole number.", "hours_to_start");
                }

                validated[canonical] = item.HoursToStart.Value;
            }

            foreach (string required in Severities)
            {
                if (!validated.ContainsKey(required))
                {
                    throw new IncidentLifecycleException(400, "VALIDATION_ERROR", $"Missing response target for {required}.", "targets");
                }
            }

            List<ResponseTarget> existing = _db.ResponseTargets.ToList();
            foreach (string severity in Severities)
            {
                ResponseTarget? row = existing.FirstOrDefault(t => t.Severity == severity);
                if (row == null)
                {
                    _db.ResponseTargets.Add(new ResponseTarget
                    {
                        Severity = severity,
                        HoursToStart = validated[severity]
                    });
                }
                else
                {
                    row.HoursToStart = validated[severity];
                }
            }

            _db.SaveChanges();
            return BuildResponse();
        }

        // Idempotently creates in-app overdue notifications (FR-018) for any Open incident past respond_by.
        // Returns the number of newly created notification rows.
        public int NotifyOverdueIncidents(NotificationService notifications, DateTime? nowUtc = null)
        {
            DateTime now = nowUtc ?? DateTime.UtcNow;

            // SQLite's immediate transaction serializes the check and insert across requests.
            using var transaction = _db.Database.CurrentTransaction == null ? _db.Database.BeginTransaction() : null;
            // PostgreSQL READ COMMITTED needs a transaction-scoped lock across concurrent scans.
            if (_db.Database.IsNpgsql())
                _db.Database.ExecuteSqlRaw("SELECT pg_advisory_xact_lock(1129925703, 19)");
            List<Incident> overdueIncidents = _db.Incidents
                .Where(i => i.Status == "Open" && i.RespondBy != null && i.RespondBy < now)
                .ToList();

            if (overdueIncidents.Count == 0)
            {
                return 0;
            }

            List<int> activeAdminIds = _db.Users
                .Where(u => u.Role == "Administrator" && u.IsActive)
                .Select(u => u.UserId)
                .ToList();

            List<int> activeStaffIds = _db.Users
                .Where(u => u.Role == "IT Staff" && u.IsActive)
                .Select(u => u.UserId)
                .ToList();

            int createdCount = 0;

            foreach (Incident incident in overdueIncidents)
            {
                string marker = $"Incident #{incident.IncidentId} is overdue";
                var recipients = new HashSet<int>(activeAdminIds);

                if (incident.AssignedTo.HasValue)
                {
                    recipients.Add(incident.AssignedTo.Value);
                }
                else
                {
                    foreach (int staffId in activeStaffIds)
                    {
                        recipients.Add(staffId);
                    }
                }

                foreach (int userId in recipients)
                {
                    bool alreadyNotified = _db.Notifications.Any(n =>
                        n.IncidentId == incident.IncidentId &&
                        n.UserId == userId &&
                        n.Message.Contains(marker));

                    if (alreadyNotified)
                    {
                        continue;
                    }

                    string message = $"{marker} ({incident.Severity} severity). Work has not started before the response target.";
                    notifications.NotifyUser(userId, incident.IncidentId, message);
                    createdCount++;
                }
            }

            if (createdCount > 0)
            {
                _db.SaveChanges();
            }

            if (transaction != null)
            {
                transaction.Commit();
                notifications.SendPendingEmails();
            }
            return createdCount;
        }

        private ResponseTargetsResponse BuildResponse()
        {
            List<ResponseTarget> rows = _db.ResponseTargets.ToList();
            var targets = new List<ResponseTargetDto>();

            foreach (string severity in Severities)
            {
                ResponseTarget? row = rows.FirstOrDefault(r => r.Severity == severity);
                targets.Add(new ResponseTargetDto
                {
                    Severity = severity,
                    HoursToStart = row != null ? row.HoursToStart : DefaultHours[severity]
                });
            }

            return new ResponseTargetsResponse { Targets = targets };
        }
    }
}
