using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.AspNetCore.Mvc;

namespace CyLog.Controllers;

[Route("api/incidents")]
public class IncidentListController : ControllerBase
{
    private readonly IncidentListService _list;
    private readonly AppDbContext _db;

    public IncidentListController(IncidentListService list, AppDbContext db)
    {
        _list = list;
        _db = db;
    }

    // FR-008: GET api/incidents?status=Open&type=Phishing&page=1
    [HttpGet]
    public IActionResult GetList(
        [FromQuery(Name = "type")] string? type,
        [FromQuery(Name = "status")] string? status,
        [FromQuery(Name = "severity")] string? severity,
        [FromQuery(Name = "assigned_to")] string? assignedTo,
        [FromQuery(Name = "date_from")] string? dateFrom,
        [FromQuery(Name = "date_to")] string? dateTo,
        [FromQuery(Name = "sort")] string? sort,
        [FromQuery(Name = "phishing_label")] string? phishingLabel,
        [FromQuery(Name = "overdue")] string? overdue,
        [FromQuery(Name = "resolution_outcome")] string? resolutionOutcome,
        [FromQuery(Name = "page")] string? page,
        [FromQuery(Name = "page_size")] string? pageSize)
    {
        try
        {
            var filter = new IncidentFilterQuery();
            filter.Type = type;
            filter.Status = status;
            filter.Severity = severity;
            filter.AssignedTo = assignedTo;
            filter.DateFrom = dateFrom;
            filter.DateTo = dateTo;
            filter.Sort = sort;
            filter.PhishingLabel = phishingLabel;
            filter.Overdue = overdue;
            filter.ResolutionOutcome = resolutionOutcome;
            filter.Page = page;
            filter.PageSize = pageSize;

            var user = GetCurrentUser();
            var result = _list.GetIncidents(user, filter);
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
