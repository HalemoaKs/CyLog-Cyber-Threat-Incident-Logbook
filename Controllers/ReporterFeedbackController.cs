using CyLog.Models;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.AspNetCore.Mvc;

namespace CyLog.Controllers
{
    // FR-014: Reporter fix confirmation endpoint (POST /api/incidents/{id}/feedback).
    // No [ApiController] so model-binding errors do not bypass ErrorResponse JSON.
    [Route("api/incidents")]
    public class ReporterFeedbackController : ControllerBase
    {
        private readonly ReporterFeedbackService _service;
        private readonly CurrentUserService _currentUserService;

        public ReporterFeedbackController(ReporterFeedbackService service, CurrentUserService currentUserService)
        {
            _service = service;
            _currentUserService = currentUserService;
        }

        // POST /api/incidents/{id}/feedback
        [HttpPost("{id:int}/feedback")]
        public IActionResult SubmitFeedback(int id, [FromBody] ReporterFeedbackRequest? request)
        {
            try
            {
                User? currentUser = _currentUserService.GetCurrentUser(User);
                ReporterFeedbackResponse result = _service.SubmitFeedback(id, request, currentUser);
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
