using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.AspNetCore.Mvc;

namespace CyLog.Controllers;

[Route("api/notifications")]
public class NotificationController : ControllerBase
{
    private readonly NotificationService _notifications;
    private readonly AppDbContext _db;

    public NotificationController(NotificationService notifications, AppDbContext db)
    {
        _notifications = notifications;
        _db = db;
    }

    // FR-018: GET api/notifications?unread=true&page=1&page_size=20
    [HttpGet]
    public IActionResult GetNotifications(
        [FromQuery(Name = "unread")] string? unread,
        [FromQuery(Name = "page")] string? page,
        [FromQuery(Name = "page_size")] string? pageSize)
    {
        try
        {
            var user = GetCurrentUser();
            var result = _notifications.GetNotifications(user, unread, page, pageSize);
            return Ok(result);
        }
        catch (IncidentLifecycleException ex)
        {
            return ErrorResult(ex);
        }
    }

    // FR-018: PATCH api/notifications/{id}/read
    [HttpPatch("{id:int}/read")]
    public IActionResult MarkRead(int id)
    {
        try
        {
            var user = GetCurrentUser();
            var result = _notifications.MarkRead(user, id);
            return Ok(result);
        }
        catch (IncidentLifecycleException ex)
        {
            return ErrorResult(ex);
        }
    }

    private IActionResult ErrorResult(IncidentLifecycleException ex)
    {
        ErrorResponse body = new ErrorResponse();
        body.Error.Code = ex.Code;
        body.Error.Message = ex.Message;
        body.Error.Field = ex.Field;

        if (ex.StatusCode == 400)
        {
            return BadRequest(body);
        }
        else if (ex.StatusCode == 401)
        {
            return Unauthorized(body);
        }
        else if (ex.StatusCode == 403)
        {
            return StatusCode(403, body);
        }
        else if (ex.StatusCode == 404)
        {
            return NotFound(body);
        }
        else
        {
            return StatusCode(ex.StatusCode, body);
        }
    }

    // TEMPORARY auth (until FR-001/002). Copied from IncidentLifecycleController.
    private User? GetCurrentUser()
    {
        string unauthenticated = Request.Headers["X-Unauthenticated"].ToString();
        if (unauthenticated.Equals("true", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string idHeader = Request.Headers["X-User-Id"].ToString().Trim();
        string roleHeader = Request.Headers["X-User-Role"].ToString().Trim();

        if (idHeader != "")
        {
            if (!int.TryParse(idHeader, out int userId))
            {
                return null;
            }

            User? user = _db.Users.FirstOrDefault(u => u.UserId == userId && u.IsActive);

            // if both headers are sent they have to match
            if (user != null && roleHeader != "" && user.Role != roleHeader)
            {
                return null;
            }

            return user;
        }
        else if (roleHeader != "")
        {
            return _db.Users.Where(u => u.Role == roleHeader && u.IsActive).OrderBy(u => u.UserId).FirstOrDefault();
        }
        else
        {
            // default: an active IT Staff user
            return _db.Users.Where(u => u.Role == "IT Staff" && u.IsActive).OrderBy(u => u.UserId).FirstOrDefault();
        }
    }
}
