using CyLog.Models;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.AspNetCore.Mvc;

namespace CyLog.Controllers
{
    // FR-019: GET / PUT /api/settings/response-targets
    // No [ApiController] so model-binding errors do not bypass ErrorResponse JSON.
    [Route("api/settings")]
    public class SettingsController : ControllerBase
    {
        private readonly ResponseTargetCalculator _calculator;
        private readonly CurrentUserService _currentUserService;

        public SettingsController(ResponseTargetCalculator calculator, CurrentUserService currentUserService)
        {
            _calculator = calculator;
            _currentUserService = currentUserService;
        }

        // GET /api/settings/response-targets
        [HttpGet("response-targets")]
        public IActionResult GetResponseTargets()
        {
            try
            {
                User? currentUser = _currentUserService.GetCurrentUser(User);
                ResponseTargetsResponse result = _calculator.GetTargets(currentUser);
                return Ok(result);
            }
            catch (IncidentLifecycleException ex)
            {
                return MakeError(ex);
            }
            catch (Exception ex) when (ex is not Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException)
            {
                return ServerError();
            }
        }

        // PUT /api/settings/response-targets
        [HttpPut("response-targets")]
        public IActionResult UpdateResponseTargets([FromBody] UpdateResponseTargetsRequest? request)
        {
            try
            {
                User? currentUser = _currentUserService.GetCurrentUser(User);
                ResponseTargetsResponse result = _calculator.UpdateTargets(request, currentUser);
                return Ok(result);
            }
            catch (IncidentLifecycleException ex)
            {
                return MakeError(ex);
            }
            catch (Exception ex) when (ex is not Microsoft.EntityFrameworkCore.DbUpdateConcurrencyException)
            {
                return ServerError();
            }
        }

        private IActionResult MakeError(IncidentLifecycleException ex)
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

        private IActionResult ServerError()
        {
            ErrorResponse body = new ErrorResponse();
            body.Error.Code = "SERVER_ERROR";
            body.Error.Message = "Something went wrong. Please try again.";
            return StatusCode(500, body);
        }
    }
}
