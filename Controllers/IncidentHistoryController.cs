using CyLog.Models;
using CyLog.Models.DTOs;
using CyLog.Services;
using CyLog.Data;
using Microsoft.AspNetCore.Mvc;

namespace CyLog.Controllers;

[Route("api/incidents")]
public class IncidentHistoryController : ControllerBase
{
    private readonly IncidentHistoryService _history;
    private readonly AppDbContext _db;

    public IncidentHistoryController(IncidentHistoryService history, AppDbContext db)
    {
        _history = history;
        _db = db;
    }

    // FR-007: read-only. There is no PUT/PATCH/DELETE for history on purpose.
    [HttpGet("{id:int}/history")]
    public IActionResult GetHistory(int id)
    {
        try
        {
            var user = GetCurrentUser();
            var result = _history.GetHistory(user, id);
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
