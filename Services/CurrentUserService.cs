using System.Security.Claims;
using CyLog.Data;
using CyLog.Models;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace CyLog.Services
{
    // Resolves the authenticated user from the session cookie claims and checks IsActive in the database.
    public class CurrentUserService
    {
        private readonly AppDbContext _db;

        public CurrentUserService(AppDbContext db)
        {
            _db = db;
        }

        public User? GetCurrentUser(ClaimsPrincipal? principal)
        {
            if (principal == null || principal.Identity == null || !principal.Identity.IsAuthenticated)
            {
                return null;
            }

            string? idClaim = principal.FindFirst(ClaimTypes.NameIdentifier)?.Value;
            if (string.IsNullOrWhiteSpace(idClaim) || !int.TryParse(idClaim, out int userId))
            {
                return null;
            }

            // always check database so deactivated users or role changes take effect immediately
            return _db.Users.AsNoTracking().FirstOrDefault(u => u.UserId == userId && u.IsActive);
        }

        public ClaimsPrincipal BuildClaimsPrincipal(User user)
        {
            List<Claim> claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.UserId.ToString()),
                new Claim(ClaimTypes.Name, user.FullName),
                new Claim(ClaimTypes.Email, user.Email),
                new Claim(ClaimTypes.Role, user.Role)
            };

            ClaimsIdentity identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            return new ClaimsPrincipal(identity);
        }
    }
}
