using CyLog.Data;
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
        private readonly AppDbContext _db;

        public PhishingController(PhishingService service, AppDbContext db)
        {
            _service = service;
            _db = db;
        }

        // FR-010: POST /api/phishing/analyze
        [HttpPost("analyze")]
        public IActionResult Analyze([FromBody] PhishingAnalyzeRequest? request)
        {
            try
            {
                User? currentUser = GetCurrentUser();
                PhishingAnalyzeResponse result = _service.AnalyzeEmail(request, currentUser);
                return Ok(result);
            }
            catch (IncidentLifecycleException ex)
            {
                return MakeError(ex);
            }
            catch (Exception)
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
                User? currentUser = GetCurrentUser();
                PhishingConvertResponse result = _service.ConvertToIncident(analysisId, request, currentUser);
                return StatusCode(201, result);
            }
            catch (IncidentLifecycleException ex)
            {
                return MakeError(ex);
            }
            catch (Exception)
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
                User? currentUser = GetCurrentUser();
                PhishingReviewResponse result = _service.ReviewPhishingLabel(id, request, currentUser);
                return Ok(result);
            }
            catch (IncidentLifecycleException ex)
            {
                return MakeError(ex);
            }
            catch (Exception)
            {
                return ServerError();
            }
        }

        // TEMPORARY auth copied from IncidentLifecycleController until FR-001/002 is done.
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
                return _db.Users.Where(u => u.Role == "IT Staff" && u.IsActive).OrderBy(u => u.UserId).FirstOrDefault();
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
