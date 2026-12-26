using CyLog.Models;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.AspNetCore.Mvc;

namespace CyLog.Controllers;

[Route("api/notifications")]
public class NotificationController : ControllerBase
{
    private readonly NotificationService _notifications;
    private readonly CurrentUserService _currentUserService;

    public NotificationController(NotificationService notifications, CurrentUserService currentUserService)
    {
        _notifications = notifications;
        _currentUserService = currentUserService;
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
            var user = _currentUserService.GetCurrentUser(User);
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
            var user = _currentUserService.GetCurrentUser(User);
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

}
