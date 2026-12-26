using System.Security.Claims;
using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace CyLog.Tests
{
    [TestFixture]
    public class AuthAndIncidentReportingTests
    {
        private SqliteConnection _connection = null!;
        private AppDbContext _db = null!;
        private AuthService _authService = null!;
        private UserService _userService = null!;
        private CurrentUserService _currentUserService = null!;
        private IncidentHistoryService _historyService = null!;
        private IncidentService _incidentService = null!;

        private User _reporter = null!;
        private User _otherReporter = null!;
        private User _staff = null!;
        private User _admin = null!;
        private User _inactiveUser = null!;

        [SetUp]
        public void SetUp()
        {
            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();

            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseSqlite(_connection)
                .Options;

            _db = new AppDbContext(options);
            _db.Database.EnsureCreated();

            string hashedPassword = BCrypt.Net.BCrypt.HashPassword("Password123!");

            _reporter = new User { FullName = "Mark Cruz", Email = "mark@school.edu", PasswordHash = hashedPassword, Role = "Reporter", IsActive = true };
            _otherReporter = new User { FullName = "Jules Diaz", Email = "jules@school.edu", PasswordHash = hashedPassword, Role = "Reporter", IsActive = true };
            _staff = new User { FullName = "Ana Reyes", Email = "ana@school.edu", PasswordHash = hashedPassword, Role = "IT Staff", IsActive = true };
            _admin = new User { FullName = "Lea Santos", Email = "lea@school.edu", PasswordHash = hashedPassword, Role = "Administrator", IsActive = true };
            _inactiveUser = new User { FullName = "Ian Inactive", Email = "ian@school.edu", PasswordHash = hashedPassword, Role = "IT Staff", IsActive = false };

            _db.Users.AddRange(_reporter, _otherReporter, _staff, _admin, _inactiveUser);
            _db.SaveChanges();

            _authService = new AuthService(_db);
            _userService = new UserService(_db);
            _currentUserService = new CurrentUserService(_db);
            _historyService = new IncidentHistoryService(_db);
            _incidentService = new IncidentService(_db, new PhishingAnalyzer(), _historyService, TestNotifications.Create(_db));
        }

        [TearDown]
        public void TearDown()
        {
            _db.Dispose();
            _connection.Dispose();
        }

        // helper analyzer that simulates an outage for FSD Section 8 fallback test
        private class FailingPhishingAnalyzer : IPhishingAnalyzer
        {
            public PhishingAnalysisResult Analyze(string description, string? emailText)
            {
                throw new InvalidOperationException("Analyzer timed out.");
            }
        }

        // =====================================================
        // FR-001: Register, Login, Lockout, Session Resolution
        // =====================================================

        [Test]
        public void Register_ValidInput_CreatesReporterWithBcryptHash()
        {
            RegisterResponse res = _authService.Register(new RegisterRequest
            {
                FullName = "New Teacher",
                Email = "Teacher@School.edu",
                Password = "SecurePassword1!"
            });

            Assert.That(res.UserId, Is.GreaterThan(0));
            Assert.That(res.FullName, Is.EqualTo("New Teacher"));
            Assert.That(res.Email, Is.EqualTo("teacher@school.edu"));
            Assert.That(res.Role, Is.EqualTo("Reporter"));

            User saved = _db.Users.First(u => u.UserId == res.UserId);
            Assert.That(saved.PasswordHash, Is.Not.EqualTo("SecurePassword1!"));
            Assert.That(BCrypt.Net.BCrypt.Verify("SecurePassword1!", saved.PasswordHash), Is.True);
        }

        [Test]
        public void Register_DuplicateEmail_ThrowsValidationError()
        {
            var ex = Assert.Throws<IncidentLifecycleException>(() => _authService.Register(new RegisterRequest
            {
                FullName = "Duplicate",
                Email = "MARK@school.edu",
                Password = "SecurePassword1!"
            }));

            Assert.That(ex!.StatusCode, Is.EqualTo(400));
            Assert.That(ex.Code, Is.EqualTo("VALIDATION_ERROR"));
            Assert.That(ex.Field, Is.EqualTo("email"));
        }

        [Test]
        public void Register_ShortPassword_ThrowsValidationError()
        {
            var ex = Assert.Throws<IncidentLifecycleException>(() => _authService.Register(new RegisterRequest
            {
                FullName = "Short Pass",
                Email = "short@school.edu",
                Password = "12345"
            }));

            Assert.That(ex!.StatusCode, Is.EqualTo(400));
            Assert.That(ex.Field, Is.EqualTo("password"));
        }

        [Test]
        public void RegisterAndLogin_CorrectPasswordSucceeds_WrongPasswordFails()
        {
            _authService.Register(new RegisterRequest
            {
                FullName = "Carlo Ramos",
                Email = "carlo@school.edu",
                Password = "MyPassword99"
            });

            // wrong password fails with generic 401 message
            var wrongEx = Assert.Throws<IncidentLifecycleException>(() => _authService.Login(new LoginRequest
            {
                Email = "carlo@school.edu",
                Password = "WrongPassword"
            }));
            Assert.That(wrongEx!.StatusCode, Is.EqualTo(401));
            Assert.That(wrongEx.Code, Is.EqualTo("UNAUTHENTICATED"));
            Assert.That(wrongEx.Message, Is.EqualTo("Incorrect email or password."));

            // correct password succeeds
            User loggedIn = _authService.Login(new LoginRequest
            {
                Email = "carlo@school.edu",
                Password = "MyPassword99"
            });
            Assert.That(loggedIn.Email, Is.EqualTo("carlo@school.edu"));
            Assert.That(loggedIn.Role, Is.EqualTo("Reporter"));
            Assert.That(loggedIn.FailedLoginAttempts, Is.EqualTo(0));
        }

        [Test]
        public void Login_UnknownEmail_ReturnsSameGeneric401Message()
        {
            var ex = Assert.Throws<IncidentLifecycleException>(() => _authService.Login(new LoginRequest
            {
                Email = "nobody@school.edu",
                Password = "Password123!"
            }));

            Assert.That(ex!.StatusCode, Is.EqualTo(401));
            Assert.That(ex.Code, Is.EqualTo("UNAUTHENTICATED"));
            Assert.That(ex.Message, Is.EqualTo("Incorrect email or password."));
        }

        [Test]
        public void Login_FiveFailedAttemptsInTenMinutes_LocksForFifteenMinutes()
        {
            DateTime start = new DateTime(2026, 10, 24, 1, 0, 0, DateTimeKind.Utc);

            // 4 failed attempts return 401
            for (int i = 0; i < 4; i++)
            {
                var ex = Assert.Throws<IncidentLifecycleException>(() => _authService.Login(
                    new LoginRequest { Email = _reporter.Email, Password = "WrongPassword" },
                    start.AddMinutes(i)));
                Assert.That(ex!.StatusCode, Is.EqualTo(401));
            }

            // 5th failed attempt locks account for 15 minutes (423)
            var lockEx = Assert.Throws<IncidentLifecycleException>(() => _authService.Login(
                new LoginRequest { Email = _reporter.Email, Password = "WrongPassword" },
                start.AddMinutes(4)));
            Assert.That(lockEx!.StatusCode, Is.EqualTo(423));
            Assert.That(lockEx.Code, Is.EqualTo("ACCOUNT_LOCKED"));
            Assert.That(lockEx.Message, Is.EqualTo("Too many attempts. Try again in 15 minutes."));

            // even with the right password, login stays locked during the 15-minute window
            var stillLocked = Assert.Throws<IncidentLifecycleException>(() => _authService.Login(
                new LoginRequest { Email = _reporter.Email, Password = "Password123!" },
                start.AddMinutes(10)));
            Assert.That(stillLocked!.StatusCode, Is.EqualTo(423));

            // after 15 minutes, login succeeds again
            User unlocked = _authService.Login(
                new LoginRequest { Email = _reporter.Email, Password = "Password123!" },
                start.AddMinutes(20));
            Assert.That(unlocked.UserId, Is.EqualTo(_reporter.UserId));
            Assert.That(unlocked.FailedLoginAttempts, Is.EqualTo(0));
            Assert.That(unlocked.LockoutUntil, Is.Null);
        }

        [Test]
        public void Login_InactiveUser_ThrowsForbidden()
        {
            var ex = Assert.Throws<IncidentLifecycleException>(() => _authService.Login(new LoginRequest
            {
                Email = _inactiveUser.Email,
                Password = "Password123!"
            }));

            Assert.That(ex!.StatusCode, Is.EqualTo(403));
            Assert.That(ex.Code, Is.EqualTo("FORBIDDEN"));
        }

        [Test]
        public void CurrentUserService_ResolvesActiveUser_AndBlocksDeactivatedUser()
        {
            ClaimsPrincipal principal = _currentUserService.BuildClaimsPrincipal(_staff);
            User? resolved = _currentUserService.GetCurrentUser(principal);
            Assert.That(resolved, Is.Not.Null);
            Assert.That(resolved!.UserId, Is.EqualTo(_staff.UserId));

            // deactivate user in DB; existing session cookie should no longer resolve
            _staff.IsActive = false;
            _db.SaveChanges();

            User? afterDeactivate = _currentUserService.GetCurrentUser(principal);
            Assert.That(afterDeactivate, Is.Null);
        }

        [Test]
        public void GetMe_WhenLoggedIn_ReturnsUserInfo_AndWhenNull_Throws401()
        {
            CurrentUserResponse me = _authService.GetMe(_staff);
            Assert.That(me.UserId, Is.EqualTo(_staff.UserId));
            Assert.That(me.Role, Is.EqualTo("IT Staff"));

            var ex = Assert.Throws<IncidentLifecycleException>(() => _authService.GetMe(null));
            Assert.That(ex!.StatusCode, Is.EqualTo(401));
            Assert.That(ex.Code, Is.EqualTo("UNAUTHENTICATED"));
        }

        // =====================================================
        // FR-002: Role-Based Access & User Management
        // =====================================================

        [Test]
        public void UpdateUser_ByReporter_Throws403Forbidden()
        {
            var ex = Assert.Throws<IncidentLifecycleException>(() => _userService.UpdateUser(
                _staff.UserId,
                new UpdateUserRequest { Role = "Administrator" },
                _reporter));

            Assert.That(ex!.StatusCode, Is.EqualTo(403));
            Assert.That(ex.Code, Is.EqualTo("FORBIDDEN"));
            Assert.That(ex.Message, Is.EqualTo("You do not have permission to view this page."));
        }

        [Test]
        public void UpdateUser_ByItStaff_Throws403Forbidden()
        {
            var ex = Assert.Throws<IncidentLifecycleException>(() => _userService.UpdateUser(
                _reporter.UserId,
                new UpdateUserRequest { Role = "IT Staff" },
                _staff));

            Assert.That(ex!.StatusCode, Is.EqualTo(403));
            Assert.That(ex.Code, Is.EqualTo("FORBIDDEN"));
        }

        [Test]
        public void UpdateUser_ByAdministrator_UpdatesRoleAndActiveStatus()
        {
            UpdateUserResponse res = _userService.UpdateUser(
                _reporter.UserId,
                new UpdateUserRequest { Role = "IT Staff", IsActive = false },
                _admin);

            Assert.That(res.Role, Is.EqualTo("IT Staff"));
            Assert.That(res.IsActive, Is.False);

            User updated = _db.Users.First(u => u.UserId == _reporter.UserId);
            Assert.That(updated.Role, Is.EqualTo("IT Staff"));
            Assert.That(updated.IsActive, Is.False);
        }

        [Test]
        public void UpdateUser_DeactivatingLastActiveAdmin_ThrowsValidationError()
        {
            var ex = Assert.Throws<IncidentLifecycleException>(() => _userService.UpdateUser(
                _admin.UserId,
                new UpdateUserRequest { IsActive = false },
                _admin));

            Assert.That(ex!.StatusCode, Is.EqualTo(400));
            Assert.That(ex.Code, Is.EqualTo("VALIDATION_ERROR"));
        }

        [Test]
        public void UpdateUser_DeactivatingResponderWithOpenIncident_FlagsAffectedIncidents()
        {
            Incident openIncident = new Incident
            {
                IncidentDate = new DateTime(2026, 10, 23),
                Description = "Assigned open incident",
                Type = "Malware",
                Severity = "High",
                ReportedBy = _reporter.UserId,
                AssignedTo = _staff.UserId,
                Status = "Investigating"
            };
            _db.Incidents.Add(openIncident);
            _db.SaveChanges();

            UpdateUserResponse res = _userService.UpdateUser(
                _staff.UserId,
                new UpdateUserRequest { IsActive = false },
                _admin);

            Assert.That(res.IsActive, Is.False);
            Assert.That(res.UnassignedResponderIncidentIds, Is.Not.Null);
            Assert.That(res.UnassignedResponderIncidentIds, Does.Contain(openIncident.IncidentId));
        }

        [Test]
        public void ListUsers_ByItStaffWithRoleFilter_ReturnsOnlyMatchingRole()
        {
            UserListResponse res = _userService.ListUsers("IT Staff", _staff);
            Assert.That(res.Items.Count, Is.EqualTo(2));
            Assert.That(res.Items.All(u => u.Role == "IT Staff"), Is.True);
        }

        [Test]
        public void ListUsers_ByReporter_Throws403Forbidden()
        {
            var ex = Assert.Throws<IncidentLifecycleException>(() => _userService.ListUsers(null, _reporter));
            Assert.That(ex!.StatusCode, Is.EqualTo(403));
            Assert.That(ex.Code, Is.EqualTo("FORBIDDEN"));
        }

        // =====================================================
        // FR-003: Incident Reporting & Single Incident View
        // =====================================================

        [Test]
        public void CreateIncident_ValidNormalReport_SavesOpenIncidentWithUniqueId()
        {
            DateTime fixedNow = new DateTime(2026, 10, 24, 1, 12, 40, DateTimeKind.Utc);

            CreateIncidentResponse res = _incidentService.CreateIncident(new CreateIncidentRequest
            {
                IncidentDate = "2026-10-23",
                Description = "Laptop was left on the bus after school.",
                Type = "Lost or Stolen Device",
                Severity = "High"
            }, _reporter, fixedNow);

            Assert.That(res.IncidentId, Is.GreaterThan(0));
            Assert.That(res.Status, Is.EqualTo("Open"));
            Assert.That(res.AssignedTo, Is.Null);
            Assert.That(res.ReportedBy, Is.EqualTo(_reporter.UserId));
            Assert.That(res.CreatedAt, Is.EqualTo("2026-10-24T09:12:40+08:00"));
            Assert.That(res.PhishingLabel, Is.Null);

            Incident saved = _db.Incidents.First(i => i.IncidentId == res.IncidentId);
            Assert.That(saved.Status, Is.EqualTo("Open"));
            Assert.That(saved.PhishingLabel, Is.EqualTo("None"));
        }

        [Test]
        public void CreateIncident_EmptyDescription_BlockedWithExactErrorMessage()
        {
            DateTime fixedNow = new DateTime(2026, 10, 24, 1, 0, 0, DateTimeKind.Utc);

            var ex = Assert.Throws<IncidentLifecycleException>(() => _incidentService.CreateIncident(new CreateIncidentRequest
            {
                IncidentDate = "2026-10-23",
                Description = "   ",
                Type = "Malware",
                Severity = "Medium"
            }, _reporter, fixedNow));

            Assert.That(ex!.StatusCode, Is.EqualTo(400));
            Assert.That(ex.Code, Is.EqualTo("VALIDATION_ERROR"));
            Assert.That(ex.Message, Is.EqualTo("Please fill in description."));
            Assert.That(ex.Field, Is.EqualTo("description"));
        }

        [Test]
        public void CreateIncident_FutureDate_BlockedWithExactErrorMessage()
        {
            DateTime fixedNow = new DateTime(2026, 10, 24, 1, 0, 0, DateTimeKind.Utc);

            var ex = Assert.Throws<IncidentLifecycleException>(() => _incidentService.CreateIncident(new CreateIncidentRequest
            {
                IncidentDate = "2026-10-25",
                Description = "Future incident test.",
                Type = "Other",
                Severity = "Low"
            }, _reporter, fixedNow));

            Assert.That(ex!.StatusCode, Is.EqualTo(400));
            Assert.That(ex.Code, Is.EqualTo("VALIDATION_ERROR"));
            Assert.That(ex.Message, Is.EqualTo("The incident date cannot be in the future."));
            Assert.That(ex.Field, Is.EqualTo("incident_date"));
        }

        [Test]
        public void CreateIncident_DescriptionOver2000Chars_BlockedWithExactErrorMessage()
        {
            DateTime fixedNow = new DateTime(2026, 10, 24, 1, 0, 0, DateTimeKind.Utc);

            var ex = Assert.Throws<IncidentLifecycleException>(() => _incidentService.CreateIncident(new CreateIncidentRequest
            {
                IncidentDate = "2026-10-24",
                Description = new string('a', 2001),
                Type = "Other",
                Severity = "Low"
            }, _reporter, fixedNow));

            Assert.That(ex!.StatusCode, Is.EqualTo(400));
            Assert.That(ex.Code, Is.EqualTo("VALIDATION_ERROR"));
            Assert.That(ex.Message, Is.EqualTo("Description is too long (maximum 2,000 characters)."));
            Assert.That(ex.Field, Is.EqualTo("description"));
        }

        [Test]
        public void CreateIncident_InvalidTypeOrSeverity_ThrowsValidationError()
        {
            DateTime fixedNow = new DateTime(2026, 10, 24, 1, 0, 0, DateTimeKind.Utc);

            var badType = Assert.Throws<IncidentLifecycleException>(() => _incidentService.CreateIncident(new CreateIncidentRequest
            {
                IncidentDate = "2026-10-24",
                Description = "Something weird happened.",
                Type = "Alien Attack",
                Severity = "Medium"
            }, _reporter, fixedNow));
            Assert.That(badType!.StatusCode, Is.EqualTo(400));
            Assert.That(badType.Field, Is.EqualTo("type"));

            var badSeverity = Assert.Throws<IncidentLifecycleException>(() => _incidentService.CreateIncident(new CreateIncidentRequest
            {
                IncidentDate = "2026-10-24",
                Description = "Something weird happened.",
                Type = "Other",
                Severity = "Extreme"
            }, _reporter, fixedNow));
            Assert.That(badSeverity!.StatusCode, Is.EqualTo(400));
            Assert.That(badSeverity.Field, Is.EqualTo("severity"));
        }

        [Test]
        public void CreateIncident_WithPhishingEmail_AlwaysSavesAndLabelsPossiblePhishingAndMasksEmail()
        {
            DateTime fixedNow = new DateTime(2026, 10, 24, 1, 0, 0, DateTimeKind.Utc);

            CreateIncidentResponse res = _incidentService.CreateIncident(new CreateIncidentRequest
            {
                IncidentDate = "2026-10-24",
                Description = "Got this email about a payroll update.",
                Type = "Other",
                Severity = "Medium",
                EmailText = "From: payroll@paypa1-secure.com\nURGENT: Dear customer, verify your password now: http://bit.ly/x1"
            }, _reporter, fixedNow);

            Assert.That(res.IncidentId, Is.GreaterThan(0));
            Assert.That(res.Status, Is.EqualTo("Open"));
            Assert.That(res.PhishingLabel, Is.EqualTo("Possible Phishing"));
            Assert.That(res.RiskLevel, Is.EqualTo("High"));
            Assert.That(res.Indicators, Is.Not.Null);
            Assert.That(res.Indicators!.Count, Is.GreaterThan(0));
            Assert.That(res.Message, Is.EqualTo("Your report was saved and marked Possible Phishing. IT will review it."));

            // BR-8: original Type ("Other") is NOT changed automatically, email_text is masked
            Incident saved = _db.Incidents.First(i => i.IncidentId == res.IncidentId);
            Assert.That(saved.Type, Is.EqualTo("Other"));
            Assert.That(saved.PhishingLabel, Is.EqualTo("Possible Phishing"));
            Assert.That(saved.PhishingReview, Is.EqualTo("Unreviewed"));
            Assert.That(saved.EmailText, Does.Contain("***@paypa1-secure.com"));
            Assert.That(saved.EmailText, Does.Not.Contain("payroll@paypa1-secure.com"));

            // linked phishing_analyses row and history entry are created
            PhishingAnalysis linked = _db.PhishingAnalyses.Single(p => p.IncidentId == res.IncidentId);
            Assert.That(linked.RiskLevel, Is.EqualTo("High"));

            IncidentHistory historyRow = _db.IncidentHistories.Single(h => h.IncidentId == res.IncidentId && h.FieldChanged == "phishing_label");
            Assert.That(historyRow.NewValue, Is.EqualTo("Possible Phishing"));
        }

        [Test]
        public void CreateIncident_WhenPhishingAnalyzerFails_StillSavesWithFallbackMessage()
        {
            DateTime fixedNow = new DateTime(2026, 10, 24, 1, 0, 0, DateTimeKind.Utc);
            IncidentService serviceWithBrokenAnalyzer = new IncidentService(_db, new FailingPhishingAnalyzer(), _historyService, TestNotifications.Create(_db));

            CreateIncidentResponse res = serviceWithBrokenAnalyzer.CreateIncident(new CreateIncidentRequest
            {
                IncidentDate = "2026-10-24",
                Description = "Suspicious message received.",
                Type = "Phishing",
                Severity = "Medium"
            }, _reporter, fixedNow);

            Assert.That(res.IncidentId, Is.GreaterThan(0));
            Assert.That(res.Status, Is.EqualTo("Open"));
            Assert.That(res.PhishingLabel, Is.Null);
            Assert.That(res.Message, Is.EqualTo("Your report was saved. The email check is unavailable, so IT will review it manually."));

            Incident saved = _db.Incidents.First(i => i.IncidentId == res.IncidentId);
            Assert.That(saved.PhishingLabel, Is.Null);
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task FailedCheckSurvivesReloadAndCompletesOnlyOnce(bool suspicious)
        {
            var broken = new IncidentService(_db, new FailingPhishingAnalyzer(), _historyService, TestNotifications.Create(_db));
            var report = broken.CreateIncident(new CreateIncidentRequest
            {
                IncidentDate = "2026-10-24", Type = "Other", Severity = "Low",
                Description = "Screen issue",
                EmailText = suspicious ? "Dear user, verify your password immediately at http://tinyurl.com/reset123." : null
            }, _reporter, new DateTime(2026, 10, 24, 1, 0, 0, DateTimeKind.Utc));
            var id = report.IncidentId;
            _db.ChangeTracker.Clear();
            Assert.That(await broken.PendingCheckIdsAsync(0, default), Is.EqualTo(new[] { id }));
            Assert.ThrowsAsync<InvalidOperationException>(() => broken.RetryCheckAsync(id, default));
            _db.ChangeTracker.Clear();
            await _incidentService.RetryCheckAsync(id, default);
            _db.ChangeTracker.Clear();
            await _incidentService.RetryCheckAsync(id, default);
            Assert.That(await broken.PendingCheckIdsAsync(0, default), Is.Empty);
            var incident = _db.Incidents.Single();
            Assert.That(incident.PhishingLabel, Is.EqualTo(suspicious ? "Possible Phishing" : "None"));
            Assert.That(incident.Type, Is.EqualTo("Other"));
            Assert.That(_db.PhishingAnalyses.Count(), Is.EqualTo(suspicious ? 1 : 0));
            Assert.That(_db.Notifications.Count(n => n.Message.Contains("on retry")), Is.EqualTo(suspicious ? 1 : 0));
            var checks = _db.IncidentHistories.Where(h => h.FieldChanged == "phishing_check")
                .OrderBy(h => h.HistoryId).ToList();
            Assert.That(checks.Select(h => h.NewValue), Is.EqualTo(new[] { "Not done", "Completed" }));
            Assert.That(checks.All(h => h.ChangedBy == _reporter.UserId), Is.True);
        }

        [Test]
        public async Task RetrySkipsClosedReviewedAndLegacyIncidents()
        {
            foreach (var kind in new[] { "closed", "reviewed", "legacy" })
            {
                var incident = new Incident { ReportedBy = _reporter.UserId, Type = "Other", Severity = "Low",
                    Status = kind == "closed" ? "Closed" : "Open", Description = kind,
                    PhishingReview = kind == "reviewed" ? "Dismissed" : null };
                _db.Incidents.Add(incident);
                _db.SaveChanges();
                if (kind != "legacy")
                    _historyService.RecordHistoryAndSave(incident.IncidentId, _reporter.UserId, "phishing_check", null, "Not done");
                await _incidentService.RetryCheckAsync(incident.IncidentId, default);
            }
            Assert.That(await _incidentService.PendingCheckIdsAsync(0, default), Is.Empty);
            Assert.That(_db.Incidents.All(i => i.PhishingLabel == null), Is.True);
        }

        [Test]
        public void CreateIncident_Unauthenticated_Throws401()
        {
            var ex = Assert.Throws<IncidentLifecycleException>(() => _incidentService.CreateIncident(new CreateIncidentRequest
            {
                IncidentDate = "2026-10-24",
                Description = "Test",
                Type = "Other",
                Severity = "Low"
            }, null));

            Assert.That(ex!.StatusCode, Is.EqualTo(401));
            Assert.That(ex.Code, Is.EqualTo("UNAUTHENTICATED"));
        }

        [Test]
        public void GetIncidentById_ReporterCanViewOwn_BlockedOnOtherReportersIncident()
        {
            DateTime fixedNow = new DateTime(2026, 10, 24, 1, 0, 0, DateTimeKind.Utc);
            CreateIncidentResponse created = _incidentService.CreateIncident(new CreateIncidentRequest
            {
                IncidentDate = "2026-10-24",
                Description = "My office PC got a popup.",
                Type = "Malware",
                Severity = "Medium"
            }, _reporter, fixedNow);

            // Reporter can view own incident
            IncidentDetailResponse ownDetail = _incidentService.GetIncidentById(created.IncidentId, _reporter);
            Assert.That(ownDetail.IncidentId, Is.EqualTo(created.IncidentId));
            Assert.That(ownDetail.IncidentDate, Is.EqualTo("2026-10-24"));
            Assert.That(ownDetail.Status, Is.EqualTo("Open"));

            // Another Reporter is denied (403)
            var denied = Assert.Throws<IncidentLifecycleException>(() => _incidentService.GetIncidentById(created.IncidentId, _otherReporter));
            Assert.That(denied!.StatusCode, Is.EqualTo(403));
            Assert.That(denied.Code, Is.EqualTo("FORBIDDEN"));

            // IT Staff and Administrator can view any incident
            IncidentDetailResponse staffView = _incidentService.GetIncidentById(created.IncidentId, _staff);
            IncidentDetailResponse adminView = _incidentService.GetIncidentById(created.IncidentId, _admin);
            Assert.That(staffView.IncidentId, Is.EqualTo(created.IncidentId));
            Assert.That(adminView.IncidentId, Is.EqualTo(created.IncidentId));
        }

        [Test]
        public void GetIncidentById_MissingIncident_Throws404()
        {
            var ex = Assert.Throws<IncidentLifecycleException>(() => _incidentService.GetIncidentById(99999, _admin));
            Assert.That(ex!.StatusCode, Is.EqualTo(404));
            Assert.That(ex.Code, Is.EqualTo("NOT_FOUND"));
        }
    }
}
