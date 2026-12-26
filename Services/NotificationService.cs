using System.Net;
using System.Net.Mail;
using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace CyLog.Services;

public class NotificationService
{
    private readonly AppDbContext _db;
    private readonly List<(string Email, int IncidentId, string Message)> _pendingEmails = new();

    internal void SendPendingEmails()
    {
        foreach (var item in _pendingEmails)
            TrySendEmail(item.Email, item.IncidentId, item.Message);
        _pendingEmails.Clear();
    }

    private readonly IConfiguration _config;
    private readonly ILogger<NotificationService> _logger;

    public NotificationService(AppDbContext db, IConfiguration config, ILogger<NotificationService> logger)
    {
        _db = db;
        _config = config;
        _logger = logger;
        // EF commits implicit transactions before SavedChanges. Explicit transactions
        // dispatch from the caller only after their outer commit succeeds.
        db.SavedChanges += (_, _) =>
        {
            if (db.Database.CurrentTransaction == null)
                SendPendingEmails();
        };
        db.SaveChangesFailed += (_, _) => _pendingEmails.Clear();
    }

    // ---------- called by other features (lifecycle, closure review, ...) ----------

    // Adds an in-app notification to the change tracker. It does NOT call SaveChanges,
    // so the caller's SaveChanges saves it together with the incident change.
    // If the Smtp settings exist, an email is also tried; a failed email never stops the in-app one.
    // An unknown user or userId <= 0 is skipped, so a notification can never break the main action.
    public void NotifyUser(int userId, int incidentId, string message)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "Notification message is required.", "message");
        }
        if (userId <= 0)
        {
            return;
        }

        var recipient = _db.Users.FirstOrDefault(u => u.UserId == userId);
        if (recipient == null || !recipient.IsActive)
        {
            return;
        }

        var note = new Notification();
        note.UserId = userId;
        note.IncidentId = incidentId;
        note.Message = message;
        note.IsRead = false;
        note.CreatedAt = DateTime.UtcNow;
        _db.Notifications.Add(note);

        _pendingEmails.Add((recipient.Email, incidentId, message));
    }

    // Same as NotifyUser but saves right away (use when no other save follows)
    public void NotifyUserAndSave(int userId, int incidentId, string message)
    {
        NotifyUser(userId, incidentId, message);
        _db.SaveChanges();
    }

    // For "waiting for closure review": tells every active Administrator. No save (see NotifyUser).
    public void NotifyAdministrators(int incidentId, string message)
    {
        var admins = _db.Users.Where(u => u.Role == "Administrator" && u.IsActive).ToList();
        foreach (var admin in admins)
        {
            NotifyUser(admin.UserId, incidentId, message);
        }
    }

    // ---------- endpoints ----------

    // GET api/notifications?unread=true&page=1 (any logged-in user, own notifications only)
    public NotificationListResponse GetNotifications(User? user, string? unread, string? page, string? pageSize)
    {
        if (user == null)
        {
            throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "Please log in first.", null);
        }

        bool onlyUnread = false;
        if (!string.IsNullOrWhiteSpace(unread))
        {
            string unreadText = unread.Trim().ToLower();
            if (unreadText == "true")
            {
                onlyUnread = true;
            }
            else if (unreadText != "false")
            {
                throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "unread must be true or false.", "unread");
            }
        }

        int pageNumber = 1;
        int size = 20;
        if (!string.IsNullOrWhiteSpace(page))
        {
            if (!int.TryParse(page, out pageNumber) || pageNumber < 1)
            {
                throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "page must be a whole number of 1 or more.", "page");
            }
        }
        if (!string.IsNullOrWhiteSpace(pageSize))
        {
            if (!int.TryParse(pageSize, out size) || size < 1)
            {
                throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "page_size must be a whole number of 1 or more.", "page_size");
            }
            if (size > 100)
            {
                size = 100; // maximum page size
            }
        }

        int myId = user.UserId;
        var query = _db.Notifications.Where(n => n.UserId == myId);
        if (onlyUnread)
        {
            query = query.Where(n => !n.IsRead);
        }

        var response = new NotificationListResponse();
        response.Page = pageNumber;
        response.PageSize = size;
        response.Total = query.Count();
        response.UnreadCount = _db.Notifications.Count(n => n.UserId == myId && !n.IsRead);

        var rows = query
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.NotificationId)
            .Skip((pageNumber - 1) * size)
            .Take(size)
            .ToList();

        foreach (var row in rows)
        {
            var item = new NotificationItemDto();
            item.NotificationId = row.NotificationId;
            item.IncidentId = row.IncidentId;
            item.Message = row.Message;
            item.IsRead = row.IsRead;
            item.CreatedAt = IncidentLifecycleService.ToIso(row.CreatedAt);
            response.Items.Add(item);
        }

        return response;
    }

    // PATCH api/notifications/{id}/read (any logged-in user, own notifications only)
    public NotificationReadResponse MarkRead(User? user, int notificationId)
    {
        if (user == null)
        {
            throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "Please log in first.", null);
        }

        var note = _db.Notifications.FirstOrDefault(n => n.NotificationId == notificationId);
        if (note == null)
        {
            throw new IncidentLifecycleException(404, "NOT_FOUND", "Notification not found.", null);
        }
        if (note.UserId != user.UserId)
        {
            throw new IncidentLifecycleException(403, "FORBIDDEN", "You can only change your own notifications.", null);
        }

        // marking an already-read notification again is fine
        if (!note.IsRead)
        {
            note.IsRead = true;
            _db.SaveChanges();
        }

        var response = new NotificationReadResponse();
        response.NotificationId = note.NotificationId;
        response.IsRead = true;
        return response;
    }

    // ---------- optional email ----------

    // Only runs when "Smtp:Host" is set in appsettings. Any failure is logged and ignored.
    private void TrySendEmail(string? toEmail, int incidentId, string message)
    {
        string? host = _config["Smtp:Host"];
        if (string.IsNullOrWhiteSpace(host) || string.IsNullOrWhiteSpace(toEmail))
        {
            return;
        }

        try
        {
            int port;
            if (!int.TryParse(_config["Smtp:Port"], out port) || port <= 0)
            {
                port = 25;
            }
            string from = _config["Smtp:From"] ?? "cylog@localhost";

            using var client = new SmtpClient(host, port);
            client.EnableSsl = _config["Smtp:EnableSsl"] == "true";
            client.Timeout = 5000;

            string? smtpUser = _config["Smtp:User"];
            if (!string.IsNullOrEmpty(smtpUser))
            {
                client.Credentials = new NetworkCredential(smtpUser, _config["Smtp:Password"]);
            }

            using var mail = new MailMessage(from, toEmail);
            mail.Subject = "CyLog: incident #" + incidentId;
            mail.Body = message;
            client.Send(mail);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Email notification failed for incident {IncidentId}", incidentId);
        }
    }
}
