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
        private readonly CurrentUserService _currentUserService;

        public IncidentLifecycleController(IncidentLifecycleService service, CurrentUserService currentUserService)
        {
            _service = service;
            _currentUserService = currentUserService;
        }

        // PUT /api/incidents/{id}/assignment
        [HttpPut("{id:int}/assignment")]
        public IActionResult AssignResponder(int id, [FromBody] AssignmentRequest? request)
        {
            try
            {
                User? currentUser = _currentUserService.GetCurrentUser(User);
                AssignmentResponse result = _service.AssignResponder(id, request, currentUser);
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

        // PATCH /api/incidents/{id}/status
        [HttpPatch("{id:int}/status")]
        public IActionResult ChangeStatus(int id, [FromBody] StatusRequest? request)
        {
            try
            {
                User? currentUser = _currentUserService.GetCurrentUser(User);
                StatusResponse result = _service.ChangeStatus(id, request, currentUser);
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

        // PUT /api/incidents/{id}/resolution
        [HttpPut("{id:int}/resolution")]
        public IActionResult SaveResolution(int id, [FromBody] ResolutionRequest? request)
        {
            try
            {
                User? currentUser = _currentUserService.GetCurrentUser(User);
                ResolutionResponse result = _service.SaveResolution(id, request, currentUser);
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
