using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.AspNetCore.Mvc;

namespace CyLog.Controllers
{
    // FR-004, FR-005, FR-006 endpoints
    [Route("api/incidents")]
    public class IncidentLifecycleController : ControllerBase
    {
        private readonly IncidentLifecycleService _service;
        private readonly AppDbContext _db;

        public IncidentLifecycleController(IncidentLifecycleService service, AppDbContext db)
        {
            _service = service;
            _db = db;
        }

        // PUT /api/incidents/{id}/assignment
        [HttpPut("{id:int}/assignment")]
        public IActionResult AssignResponder(int id, [FromBody] AssignmentRequest? request)
        {
            try
            {
                User? currentUser = GetCurrentUser();
                AssignmentResponse result = _service.AssignResponder(id, request, currentUser);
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

        // PATCH /api/incidents/{id}/status
        [HttpPatch("{id:int}/status")]
        public IActionResult ChangeStatus(int id, [FromBody] StatusRequest? request)
        {
            try
            {
                User? currentUser = GetCurrentUser();
                StatusResponse result = _service.ChangeStatus(id, request, currentUser);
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

        // PUT /api/incidents/{id}/resolution
        [HttpPut("{id:int}/resolution")]
        public IActionResult SaveResolution(int id, [FromBody] ResolutionRequest? request)
        {
            try
            {
                User? currentUser = GetCurrentUser();
                ResolutionResponse result = _service.SaveResolution(id, request, currentUser);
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

        // TEMPORARY until the real login (FR-001/002) is done, so we can test every role in Postman.
        //   no headers                  -> first active IT Staff user
        //   X-User-Id: 2                -> that user (must be active)
        //   X-User-Role: Administrator  -> first active user with that role
        //   X-Unauthenticated: true     -> not logged in (401)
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

        // builds the error JSON and picks the right HTTP status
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
