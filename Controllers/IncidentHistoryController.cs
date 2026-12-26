using CyLog.Models;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.AspNetCore.Mvc;

namespace CyLog.Controllers;

[Route("api/incidents")]
public class IncidentHistoryController : ControllerBase
{
    private readonly IncidentHistoryService _history;
    private readonly CurrentUserService _currentUserService;

    public IncidentHistoryController(IncidentHistoryService history, CurrentUserService currentUserService)
    {
        _history = history;
        _currentUserService = currentUserService;
    }

    // FR-007: read-only. There is no PUT/PATCH/DELETE for history on purpose.
    [HttpGet("{id:int}/history")]
    public IActionResult GetHistory(int id)
    {
        try
        {
            var user = _currentUserService.GetCurrentUser(User);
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

}
