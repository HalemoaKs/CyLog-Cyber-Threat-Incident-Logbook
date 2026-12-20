using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.AspNetCore.Mvc;

namespace CyLog.Controllers
{
    // FR-016: Incident notes endpoints (no [ApiController] so our ErrorResponse JSON is always used).
    [Route("api/incidents")]
    public class NoteController : ControllerBase
    {
        private readonly IncidentNoteService _service;
        private readonly AppDbContext _db;

        public NoteController(IncidentNoteService service, AppDbContext db)
        {
            _service = service;
            _db = db;
        }

        // GET /api/incidents/{id}/notes
        [HttpGet("{id:int}/notes")]
        public IActionResult GetNotes(int id)
        {
            try
            {
                User? currentUser = GetCurrentUser();
                NoteListResponse result = _service.GetNotes(id, currentUser);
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

        // POST /api/incidents/{id}/notes
        [HttpPost("{id:int}/notes")]
        public IActionResult AddNote(int id, [FromBody] CreateNoteRequest? request)
        {
            try
            {
                User? currentUser = GetCurrentUser();
                CreateNoteResponse result = _service.AddNote(id, request, currentUser);
                // FSD Section 7: returns 201 Created with { note_id, author_id, created_at }.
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
