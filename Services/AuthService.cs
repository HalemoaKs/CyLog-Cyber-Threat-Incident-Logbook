using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;

namespace CyLog.Services
{
    // FR-001 (register, login, logout) and FR-002 (current user info)
    public class AuthService
    {
        private readonly AppDbContext _db;

        private const int MaxFailedAttempts = 5;
        private static readonly TimeSpan AttemptWindow = TimeSpan.FromMinutes(10);
        private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

        public AuthService(AppDbContext db)
        {
            _db = db;
        }

        // =====================================================
        // FR-001: Register a new Reporter account
        // =====================================================
        public RegisterResponse Register(RegisterRequest? request)
        {
            if (request == null)
            {
                throw ValidationError("Please fill in full name.", "full_name");
            }

            string fullName = (request.FullName ?? "").Trim();
            if (fullName == "")
            {
                throw ValidationError("Please fill in full name.", "full_name");
            }

            string email = (request.Email ?? "").Trim().ToLowerInvariant();
            if (email == "")
            {
                throw ValidationError("Please fill in email.", "email");
            }

            if (!IsValidEmail(email))
            {
                throw ValidationError("Enter a valid email address.", "email");
            }

            string password = request.Password ?? "";
            if (string.IsNullOrWhiteSpace(password))
            {
                throw ValidationError("Please fill in password.", "password");
            }

            if (password.Length < 8)
            {
                throw ValidationError("Password must be at least 8 characters.", "password");
            }

            bool emailExists = _db.Users.Any(u => u.Email.ToLower() == email);
            if (emailExists)
            {
                throw ValidationError("An account with this email already exists.", "email");
            }

            // FSD Section 7 & 9: public registration always creates a Reporter with bcrypt hash
            User user = new User
            {
                FullName = fullName,
                Email = email,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(password),
                Role = "Reporter",
                IsActive = true
            };

            _db.Users.Add(user);
            _db.SaveChanges();

            return new RegisterResponse
            {
                UserId = user.UserId,
                FullName = user.FullName,
                Email = user.Email,
                Role = user.Role
            };
        }

        // =====================================================
        // FR-001: Login with email, password, and lockout check
        // =====================================================
        public User Login(LoginRequest? request, DateTime? nowUtc = null)
        {
            if (request == null)
            {
                throw ValidationError("Please fill in email.", "email");
            }

            string email = (request.Email ?? "").Trim().ToLowerInvariant();
            if (email == "")
            {
                throw ValidationError("Please fill in email.", "email");
            }

            string password = request.Password ?? "";
            if (password == "")
            {
                throw ValidationError("Please fill in password.", "password");
            }

            DateTime now = nowUtc ?? DateTime.UtcNow;

            User? user = _db.Users.FirstOrDefault(u => u.Email.ToLower() == email);
            if (user == null)
            {
                // FSD Section 8: do not reveal whether email or password was wrong
                throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "Incorrect email or password.");
            }

            // FSD Section 8: check active 15-minute lockout before verifying password
            if (user.LockoutUntil.HasValue && user.LockoutUntil.Value > now)
            {
                throw new IncidentLifecycleException(423, "ACCOUNT_LOCKED", "Too many attempts. Try again in 15 minutes.");
            }

            // clear expired lockout state
            if (user.LockoutUntil.HasValue && user.LockoutUntil.Value <= now)
            {
                user.FailedLoginAttempts = 0;
                user.FirstFailedLoginAt = null;
                user.LockoutUntil = null;
            }

            bool passwordMatches = VerifyPasswordSafe(password, user.PasswordHash);
            if (!passwordMatches)
            {
                // 5 failed logins within a 10-minute window locks the account for 15 minutes
                if (!user.FirstFailedLoginAt.HasValue || (now - user.FirstFailedLoginAt.Value) > AttemptWindow)
                {
                    user.FirstFailedLoginAt = now;
                    user.FailedLoginAttempts = 1;
                }
                else
                {
                    user.FailedLoginAttempts += 1;
                }

                if (user.FailedLoginAttempts >= MaxFailedAttempts)
                {
                    user.LockoutUntil = now.Add(LockoutDuration);
                    _db.SaveChanges();
                    throw new IncidentLifecycleException(423, "ACCOUNT_LOCKED", "Too many attempts. Try again in 15 minutes.");
                }

                _db.SaveChanges();
                throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "Incorrect email or password.");
            }

            if (!user.IsActive)
            {
                throw new IncidentLifecycleException(403, "FORBIDDEN", "This account has been deactivated.");
            }

            // reset failed login counters on successful login
            if (user.FailedLoginAttempts > 0 || user.FirstFailedLoginAt.HasValue || user.LockoutUntil.HasValue)
            {
                user.FailedLoginAttempts = 0;
                user.FirstFailedLoginAt = null;
                user.LockoutUntil = null;
                _db.SaveChanges();
            }

            return user;
        }

        // =====================================================
        // FR-002: Current logged-in user and role
        // =====================================================
        public CurrentUserResponse GetMe(User? currentUser)
        {
            if (currentUser == null)
            {
                throw new IncidentLifecycleException(401, "UNAUTHENTICATED", "You must be logged in.");
            }

            return new CurrentUserResponse
            {
                UserId = currentUser.UserId,
                FullName = currentUser.FullName,
                Email = currentUser.Email,
                Role = currentUser.Role,
                IsActive = currentUser.IsActive
            };
        }

        private static bool VerifyPasswordSafe(string password, string? hash)
        {
            if (string.IsNullOrWhiteSpace(hash))
            {
                return false;
            }

            try
            {
                return BCrypt.Net.BCrypt.Verify(password, hash);
            }
            catch (Exception)
            {
                return false;
            }
        }

        private static bool IsValidEmail(string email)
        {
            if (email.Contains(' '))
            {
                return false;
            }

            int atIndex = email.IndexOf('@');
            if (atIndex <= 0 || atIndex != email.LastIndexOf('@'))
            {
                return false;
            }

            int dotIndex = email.IndexOf('.', atIndex + 2);
            return dotIndex > atIndex + 1 && dotIndex < email.Length - 1;
        }

        private static IncidentLifecycleException ValidationError(string message, string? field = null)
        {
            return new IncidentLifecycleException(400, "VALIDATION_ERROR", message, field);
        }
    }
}
