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
        private readonly CurrentUserService _currentUserService;

        public NoteController(IncidentNoteService service, CurrentUserService currentUserService)
        {
            _service = service;
            _currentUserService = currentUserService;
        }

        // GET /api/incidents/{id}/notes
        [HttpGet("{id:int}/notes")]
        public IActionResult GetNotes(int id)
        {
            try
            {
                User? currentUser = _currentUserService.GetCurrentUser(User);
                NoteListResponse result = _service.GetNotes(id, currentUser);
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

        // POST /api/incidents/{id}/notes
        [HttpPost("{id:int}/notes")]
        public IActionResult AddNote(int id, [FromBody] CreateNoteRequest? request)
        {
            try
            {
                User? currentUser = _currentUserService.GetCurrentUser(User);
                CreateNoteResponse result = _service.AddNote(id, request, currentUser);
                // FSD Section 7: returns 201 Created with { note_id, author_id, created_at }.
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
