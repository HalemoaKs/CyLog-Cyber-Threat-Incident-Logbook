using CyLog.Models;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.AspNetCore.Mvc;

namespace CyLog.Controllers;

[Route("api/incidents")]
public class IncidentListController : ControllerBase
{
    private readonly IncidentListService _list;
    private readonly CurrentUserService _currentUserService;

    public IncidentListController(IncidentListService list, CurrentUserService currentUserService)
    {
        _list = list;
        _currentUserService = currentUserService;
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

            var user = _currentUserService.GetCurrentUser(User);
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

}
