using CyLog.Models;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.AspNetCore.Mvc;

namespace CyLog.Controllers
{
    // FR-017: GET /api/incidents/{id}/checklist and PATCH /api/incidents/{id}/checklist/{item_id}
    // No [ApiController] so model-binding errors do not bypass ErrorResponse JSON.
    [Route("api/incidents")]
    public class ChecklistController : ControllerBase
    {
        private readonly ChecklistService _service;
        private readonly CurrentUserService _currentUserService;

        public ChecklistController(ChecklistService service, CurrentUserService currentUserService)
        {
            _service = service;
            _currentUserService = currentUserService;
        }

        // GET /api/incidents/{id}/checklist
        [HttpGet("{id:int}/checklist")]
        public IActionResult GetChecklist(int id)
        {
            try
            {
                User? currentUser = _currentUserService.GetCurrentUser(User);
                ChecklistResponse result = _service.GetChecklist(id, currentUser);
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

        // PATCH /api/incidents/{id}/checklist/{item_id}
        [HttpPatch("{id:int}/checklist/{itemId:int}")]
        public IActionResult UpdateChecklistItem(int id, int itemId, [FromBody] UpdateChecklistItemRequest? request)
        {
            try
            {
                User? currentUser = _currentUserService.GetCurrentUser(User);
                UpdateChecklistItemResponse result = _service.UpdateChecklistItem(id, itemId, request, currentUser);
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
