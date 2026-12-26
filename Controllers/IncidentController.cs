using CyLog.Models;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.AspNetCore.Mvc;

namespace CyLog.Controllers
{
    // FR-003: Create incident (POST /api/incidents) and view single incident (GET /api/incidents/{id})
    // No [ApiController] so model-binding errors do not bypass ErrorResponse JSON.
    [Route("api/incidents")]
    public class IncidentController : ControllerBase
    {
        private readonly IncidentService _service;
        private readonly CurrentUserService _currentUserService;

        public IncidentController(IncidentService service, CurrentUserService currentUserService)
        {
            _service = service;
            _currentUserService = currentUserService;
        }

        // POST /api/incidents
        [HttpPost]
        public IActionResult CreateIncident([FromBody] CreateIncidentRequest? request)
        {
            try
            {
                User? currentUser = _currentUserService.GetCurrentUser(User);
                CreateIncidentResponse result = _service.CreateIncident(request, currentUser);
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

        // GET /api/incidents/{id}
        [HttpGet("{id:int}")]
        public IActionResult GetIncident(int id)
        {
            try
            {
                User? currentUser = _currentUserService.GetCurrentUser(User);
                IncidentDetailResponse result = _service.GetIncidentById(id, currentUser);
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
