using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;

namespace CyLog.Services
{
    // FR-002: Role-based user management (GET /api/users, PATCH /api/users/{id})
    public class UserService
    {
        private readonly AppDbContext _db;

        private static readonly string[] AllowedRoles = { "Reporter", "IT Staff", "Administrator" };

        public UserService(AppDbContext db)
        {
            _db = db;
        }

        // =====================================================
        // GET /api/users (IT Staff, Administrator)
        // =====================================================
        public UserListResponse ListUsers(string? roleFilter, User? currentUser)
        {
            if (currentUser == null)
            {
                throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "You must be logged in.");
            }

            // FSD Section 7: IT Staff and Administrator can list users (used to pick responders)
            if (currentUser.Role != "IT Staff" && currentUser.Role != "Administrator")
            {
                throw new IncidentLifecycleException(403, "FORBIDDEN", "You do not have permission to view this page.");
            }

            IQueryable<User> query = _db.Users;

            if (!string.IsNullOrWhiteSpace(roleFilter))
            {
                string? cleanRole = NormalizeRole(roleFilter);
                if (cleanRole == null)
                {
                    throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "Role must be Reporter, IT Staff, or Administrator.", "role");
                }

                query = query.Where(u => u.Role == cleanRole);
            }

            List<UserItemDto> items = query
                .OrderBy(u => u.UserId)
                .Select(u => new UserItemDto
                {
                    UserId = u.UserId,
                    FullName = u.FullName,
                    Email = u.Email,
                    Role = u.Role,
                    IsActive = u.IsActive
                })
                .ToList();

            return new UserListResponse { Items = items };
        }

        // =====================================================
        // PATCH /api/users/{id} (Administrator only)
        // =====================================================
        public UpdateUserResponse UpdateUser(int targetUserId, UpdateUserRequest? request, User? currentUser)
        {
            if (currentUser == null)
            {
                throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "You must be logged in.");
            }

            // FSD Section 4 & 8: only Administrator can manage users and roles
            if (currentUser.Role != "Administrator")
            {
                throw new IncidentLifecycleException(403, "FORBIDDEN", "You do not have permission to view this page.");
            }

            User? target = _db.Users.FirstOrDefault(u => u.UserId == targetUserId);
            if (target == null)
            {
                throw new IncidentLifecycleException(404, "NOT_FOUND", "User not found.");
            }

            if (request == null || (request.Role == null && request.IsActive == null))
            {
                throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "Provide a role or active status to update.");
            }

            string newRole = target.Role;
            if (request.Role != null)
            {
                string? cleanRole = NormalizeRole(request.Role);
                if (cleanRole == null)
                {
                    throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "Role must be Reporter, IT Staff, or Administrator.", "role");
                }
                newRole = cleanRole;
            }

            bool newIsActive = request.IsActive ?? target.IsActive;

            // guard: do not remove or deactivate the only active Administrator
            bool removingActiveAdmin = target.Role == "Administrator" && target.IsActive && (newRole != "Administrator" || !newIsActive);
            if (removingActiveAdmin)
            {
                int activeAdminCount = _db.Users.Count(u => u.Role == "Administrator" && u.IsActive);
                if (activeAdminCount <= 1)
                {
                    throw new IncidentLifecycleException(400, "VALIDATION_ERROR", "Cannot remove or deactivate the only active Administrator.");
                }
            }

            bool wasActive = target.IsActive;
            target.Role = newRole;
            target.IsActive = newIsActive;
            _db.SaveChanges();

            // FSD Section 8 edge case: when a responder is deactivated, surface their active assigned incidents for reassignment
            // (reads incidents only; does not modify FR-004's assigned_to column)
            List<int>? affectedIncidents = null;
            if (wasActive && !target.IsActive)
            {
                List<int> openAssigned = _db.Incidents
                    .Where(i => i.AssignedTo == target.UserId && i.Status != "Closed")
                    .OrderBy(i => i.IncidentId)
                    .Select(i => i.IncidentId)
                    .ToList();

                if (openAssigned.Count > 0)
                {
                    affectedIncidents = openAssigned;
                }
            }

            return new UpdateUserResponse
            {
                UserId = target.UserId,
                FullName = target.FullName,
                Email = target.Email,
                Role = target.Role,
                IsActive = target.IsActive,
                UnassignedResponderIncidentIds = affectedIncidents
            };
        }

        public static string? NormalizeRole(string? rawRole)
        {
            string trimmed = (rawRole ?? "").Trim();
            foreach (string allowed in AllowedRoles)
            {
                if (allowed.Equals(trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    return allowed;
                }
            }

            return null;
        }
    }
}
