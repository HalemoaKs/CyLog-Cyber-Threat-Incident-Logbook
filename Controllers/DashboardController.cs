using CyLog.Models;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.AspNetCore.Mvc;

namespace CyLog.Controllers;

[Route("api/dashboard")]
public class DashboardController : ControllerBase
{
    private readonly DashboardService _dashboard;
    private readonly CurrentUserService _currentUserService;

    public DashboardController(DashboardService dashboard, CurrentUserService currentUserService)
    {
        _dashboard = dashboard;
        _currentUserService = currentUserService;
    }

    // FR-012: GET api/dashboard/summary
    [HttpGet("summary")]
    public IActionResult GetSummary()
    {
        try
        {
            var user = _currentUserService.GetCurrentUser(User);
            var result = _dashboard.GetSummary(user);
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
