using System.Security.Claims;
using CyLog.Models;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;

namespace CyLog.Controllers
{
    // FR-001 (register, login, logout) and FR-002 (me)
    // No [ApiController] so model-binding errors do not bypass ErrorResponse JSON.
    [Route("api/auth")]
    public class AuthController : ControllerBase
    {
        private readonly AuthService _authService;
        private readonly CurrentUserService _currentUserService;

        public AuthController(AuthService authService, CurrentUserService currentUserService)
        {
            _authService = authService;
            _currentUserService = currentUserService;
        }

        // POST /api/auth/register
        [Microsoft.AspNetCore.Authorization.AllowAnonymous]
        [HttpPost("register")]
        public IActionResult Register([FromBody] RegisterRequest? request)
        {
            try
            {
                RegisterResponse result = _authService.Register(request);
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

        // POST /api/auth/login
        [Microsoft.AspNetCore.Authorization.AllowAnonymous]
        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginRequest? request)
        {
            try
            {
                User user = _authService.Login(request);

                ClaimsPrincipal principal = _currentUserService.BuildClaimsPrincipal(user);
                AuthenticationProperties props = new AuthenticationProperties
                {
                    IsPersistent = false,
                    AllowRefresh = true
                };

                await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal, props);

                LoginResponse result = new LoginResponse
                {
                    UserId = user.UserId,
                    FullName = user.FullName,
                    Role = user.Role
                };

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

        // POST /api/auth/logout
        [HttpPost("logout")]
        public async Task<IActionResult> Logout()
        {
            try
            {
                User? currentUser = _currentUserService.GetCurrentUser(User);
                if (currentUser == null)
                {
                    throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "You must be logged in.");
                }

                await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                return Ok(new LogoutResponse { LoggedOut = true });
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

        // GET /api/auth/me
        [HttpGet("me")]
        public IActionResult Me()
        {
            try
            {
                User? currentUser = _currentUserService.GetCurrentUser(User);
                CurrentUserResponse result = _authService.GetMe(currentUser);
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
