using System.Text;
using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.AspNetCore.Mvc;

namespace CyLog.Controllers;

[Route("api/incidents")]
public class IncidentExportController : ControllerBase
{
    private readonly IncidentExportService _export;
    private readonly AppDbContext _db;

    public IncidentExportController(IncidentExportService export, AppDbContext db)
    {
        _export = export;
        _db = db;
    }

    // FR-009: GET api/incidents/export?status=Resolved&date_from=2026-10-01
    // Same filters as the list. page and page_size are not used (all rows are exported).
    [HttpGet("export")]
    public IActionResult Export(
        [FromQuery(Name = "type")] string? type,
        [FromQuery(Name = "status")] string? status,
        [FromQuery(Name = "severity")] string? severity,
        [FromQuery(Name = "assigned_to")] string? assignedTo,
        [FromQuery(Name = "date_from")] string? dateFrom,
        [FromQuery(Name = "date_to")] string? dateTo,
        [FromQuery(Name = "sort")] string? sort,
        [FromQuery(Name = "phishing_label")] string? phishingLabel,
        [FromQuery(Name = "overdue")] string? overdue,
        [FromQuery(Name = "resolution_outcome")] string? resolutionOutcome)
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

            var user = GetCurrentUser();
            string csv = _export.BuildCsv(user, filter);

            // UTF-8 with BOM so Excel shows accents correctly
            var encoding = new UTF8Encoding(true);
            byte[] bom = encoding.GetPreamble();
            byte[] body = encoding.GetBytes(csv);
            byte[] bytes = new byte[bom.Length + body.Length];
            bom.CopyTo(bytes, 0);
            body.CopyTo(bytes, bom.Length);

            string fileName = "incidents-export-" + DateTime.UtcNow.AddHours(8).ToString("yyyy-MM-dd") + ".csv";
            return File(bytes, "text/csv", fileName);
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
