using CyLog.Models;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.AspNetCore.Mvc;

namespace CyLog.Controllers
{
    // Removed [ApiController] so model-binding errors do not bypass our standard ErrorResponse JSON.
    // Handles FR-010 (POST /api/phishing/analyze) and FR-015 (PATCH /api/incidents/{id}/phishing-review).
    [Route("api/phishing")]
    public class PhishingController : ControllerBase
    {
        private readonly PhishingService _service;
        private readonly CurrentUserService _currentUserService;

        public PhishingController(PhishingService service, CurrentUserService currentUserService)
        {
            _service = service;
            _currentUserService = currentUserService;
        }

        // FR-010: POST /api/phishing/analyze
        [HttpPost("analyze")]
        public IActionResult Analyze([FromBody] PhishingAnalyzeRequest? request)
        {
            try
            {
                User? currentUser = _currentUserService.GetCurrentUser(User);
                PhishingAnalyzeResponse result = _service.AnalyzeEmail(request, currentUser);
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

        // FR-011: POST /api/phishing/{analysis_id}/convert
        [HttpPost("{analysisId:int}/convert")]
        public IActionResult Convert(int analysisId, [FromBody] PhishingConvertRequest? request)
        {
            try
            {
                User? currentUser = _currentUserService.GetCurrentUser(User);
                PhishingConvertResponse result = _service.ConvertToIncident(analysisId, request, currentUser);
                return StatusCode(201, result);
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

        // FR-015: PATCH /api/incidents/{id}/phishing-review
        // Leading "/" overrides the class-level [Route("api/phishing")] to match FSD Section 7.
        [HttpPatch("/api/incidents/{id:int}/phishing-review")]
        public IActionResult ReviewPhishingLabel(int id, [FromBody] PhishingReviewRequest? request)
        {
            try
            {
                User? currentUser = _currentUserService.GetCurrentUser(User);
                PhishingReviewResponse result = _service.ReviewPhishingLabel(id, request, currentUser);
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
