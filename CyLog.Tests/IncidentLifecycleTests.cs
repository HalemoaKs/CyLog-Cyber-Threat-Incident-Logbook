using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;

namespace CyLog.Tests
{
    public class IncidentLifecycleTests
    {
        // in-memory SQLite so foreign keys work like the real database
        private SqliteConnection _connection = null!;
        private AppDbContext _db = null!;
        private IncidentLifecycleService _service = null!;

        private User _reporter = null!;
        private User _admin = null!;
        private User _inactiveStaff = null!;
        private User _staffA = null!;
        private User _staffB = null!;

        [SetUp]
        public void SetUp()
        {
            _connection = new SqliteConnection("DataSource=:memory:");
            _connection.Open();

            var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
            _db = new AppDbContext(options);
            _db.Database.EnsureCreated();

            _reporter = new User { FullName = "Reporter", Email = "r@test.com", Role = "Reporter", IsActive = true };
            _admin = new User { FullName = "Admin", Email = "a@test.com", Role = "Administrator", IsActive = true };
            _inactiveStaff = new User { FullName = "Inactive", Email = "i@test.com", Role = "IT Staff", IsActive = false };
            _staffA = new User { FullName = "Staff A", Email = "sa@test.com", Role = "IT Staff", IsActive = true };
            _staffB = new User { FullName = "Staff B", Email = "sb@test.com", Role = "IT Staff", IsActive = true };
            _db.Users.AddRange(_reporter, _admin, _inactiveStaff, _staffA, _staffB);
            _db.SaveChanges();

            var notifications = new NotificationService(
                _db,
                new ConfigurationBuilder().Build(),
                NullLogger<NotificationService>.Instance);
            _service = new IncidentLifecycleService(_db, new IncidentHistoryService(_db), notifications);
        }

        [TearDown]
        public void TearDown()
        {
            _db.Dispose();
            _connection.Dispose();
        }

        // ---------- helpers ----------

        private Incident MakeIncident(string status = "Open", int? assignedTo = null)
        {
            Incident incident = new Incident
            {
                IncidentDate = DateTime.UtcNow,
                Description = "Test incident",
                Type = "Phishing",
                Severity = "High",
                ReportedBy = _reporter.UserId,
                Status = status,
                AssignedTo = assignedTo
            };
            _db.Incidents.Add(incident);
            _db.SaveChanges();
            return incident;
        }

        private ResolutionRequest ValidResolution()
        {
            return new ResolutionRequest
            {
                ResolutionOutcome = "Fixed",
                ResolutionSummary = "Email confirmed as phishing; sender blocked.",
                ActionTaken = "Reset the affected password and warned staff.",
                RootCause = "User clicked a look-alike payroll link."
            };
        }

        private void AssertError(IncidentLifecycleException? ex, int statusCode, string code, string message)
        {
            Assert.That(ex, Is.Not.Null);
            Assert.That(ex!.StatusCode, Is.EqualTo(statusCode));
            Assert.That(ex.Code, Is.EqualTo(code));
            Assert.That(ex.Message, Is.EqualTo(message));
        }

        // ---------- FR-004: assignment ----------

        [Test]
        public void AssignResponder_ByItStaff_SavesAssignment()
        {
            Incident incident = MakeIncident();

            AssignmentResponse result = _service.AssignResponder(incident.IncidentId,
                new AssignmentRequest { AssignedTo = _staffB.UserId }, _staffA);

            Assert.That(result.AssignedTo, Is.EqualTo(_staffB.UserId));
            Assert.That(_db.Incidents.Find(incident.IncidentId)!.AssignedTo, Is.EqualTo(_staffB.UserId));
        }

        [Test]
        public void AssignResponder_AdministratorCanBeAssigned()
        {
            Incident incident = MakeIncident();

            _service.AssignResponder(incident.IncidentId, new AssignmentRequest { AssignedTo = _admin.UserId }, _admin);

            Assert.That(_db.Incidents.Find(incident.IncidentId)!.AssignedTo, Is.EqualTo(_admin.UserId));
        }

        [Test]
        public void AssignResponder_ByReporter_IsForbidden()
        {
            Incident incident = MakeIncident();

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _service.AssignResponder(incident.IncidentId, new AssignmentRequest { AssignedTo = _staffA.UserId }, _reporter));

            Assert.That(ex!.StatusCode, Is.EqualTo(403));
            Assert.That(ex.Code, Is.EqualTo("FORBIDDEN"));
        }

        [Test]
        public void AssignResponder_NotLoggedIn_Returns401()
        {
            Incident incident = MakeIncident();

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _service.AssignResponder(incident.IncidentId, new AssignmentRequest { AssignedTo = _staffA.UserId }, null));

            Assert.That(ex!.StatusCode, Is.EqualTo(401));
            Assert.That(ex.Code, Is.EqualTo("UNAUTHENTICATED"));
        }

        [Test]
        public void AssignResponder_InactiveUser_IsValidationError()
        {
            Incident incident = MakeIncident();

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _service.AssignResponder(incident.IncidentId, new AssignmentRequest { AssignedTo = _inactiveStaff.UserId }, _admin));

            Assert.That(ex!.StatusCode, Is.EqualTo(400));
            Assert.That(ex.Code, Is.EqualTo("VALIDATION_ERROR"));
        }

        [Test]
        public void AssignResponder_ReporterAsResponder_IsValidationError()
        {
            Incident incident = MakeIncident();

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _service.AssignResponder(incident.IncidentId, new AssignmentRequest { AssignedTo = _reporter.UserId }, _admin));

            Assert.That(ex!.StatusCode, Is.EqualTo(400));
            Assert.That(ex.Code, Is.EqualTo("VALIDATION_ERROR"));
        }

        [Test]
        public void AssignResponder_CanReassignWhileResolved()
        {
            Incident incident = MakeIncident("Resolved", _staffA.UserId);

            _service.AssignResponder(incident.IncidentId, new AssignmentRequest { AssignedTo = _staffB.UserId }, _admin);

            Assert.That(_db.Incidents.Find(incident.IncidentId)!.AssignedTo, Is.EqualTo(_staffB.UserId));
        }

        // ---------- FR-005: status ----------

        [Test]
        public void ChangeStatus_OpenToInvestigating_WorksForAssignedResponder()
        {
            Incident incident = MakeIncident("Open", _staffA.UserId);

            StatusResponse result = _service.ChangeStatus(incident.IncidentId,
                new StatusRequest { Status = "Investigating" }, _staffA);

            Assert.That(result.Status, Is.EqualTo("Investigating"));
        }

        [Test]
        public void ChangeStatus_WithoutResponder_IsBlocked()
        {
            Incident incident = MakeIncident("Open", null);

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _service.ChangeStatus(incident.IncidentId, new StatusRequest { Status = "Investigating" }, _admin));

            AssertError(ex, 400, "VALIDATION_ERROR", "Assign a responder before changing the status.");
        }

        [Test]
        public void ChangeStatus_SkippingAStep_IsBlocked()
        {
            Incident incident = MakeIncident("Open", _staffA.UserId);

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _service.ChangeStatus(incident.IncidentId, new StatusRequest { Status = "Resolved" }, _staffA));

            AssertError(ex, 400, "VALIDATION_ERROR", "Status must move one step at a time.");
        }

        [Test]
        public void ChangeStatus_UnassignedItStaff_IsForbidden()
        {
            Incident incident = MakeIncident("Open", _staffA.UserId);

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _service.ChangeStatus(incident.IncidentId, new StatusRequest { Status = "Investigating" }, _staffB));

            Assert.That(ex!.StatusCode, Is.EqualTo(403));
            Assert.That(ex.Code, Is.EqualTo("FORBIDDEN"));
        }

        [Test]
        public void ChangeStatus_ToResolved_WithoutOutcome_IsBlocked()
        {
            Incident incident = MakeIncident("Investigating", _staffA.UserId);

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _service.ChangeStatus(incident.IncidentId, new StatusRequest { Status = "Resolved" }, _staffA));

            AssertError(ex, 400, "VALIDATION_ERROR", "Choose a resolution outcome before marking Resolved.");
        }

        [Test]
        public void ChangeStatus_ToResolved_WithoutDetails_IsBlocked()
        {
            Incident incident = MakeIncident("Investigating", _staffA.UserId);
            incident.ResolutionOutcome = "Fixed";
            _db.SaveChanges();

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _service.ChangeStatus(incident.IncidentId, new StatusRequest { Status = "Resolved" }, _staffA));

            AssertError(ex, 400, "VALIDATION_ERROR", "Enter the resolution details before marking Resolved.");
        }

        [Test]
        public void ChangeStatus_FullFlow_OpenToResolved()
        {
            Incident incident = MakeIncident("Open", _staffA.UserId);

            _service.ChangeStatus(incident.IncidentId, new StatusRequest { Status = "Investigating" }, _staffA);
            _service.SaveResolution(incident.IncidentId, ValidResolution(), _staffA);
            StatusResponse result = _service.ChangeStatus(incident.IncidentId, new StatusRequest { Status = "Resolved" }, _staffA);

            Assert.That(result.Status, Is.EqualTo("Resolved"));
            Assert.That(_db.Incidents.Find(incident.IncidentId)!.Status, Is.EqualTo("Resolved"));
        }

        [Test]
        public void ChangeStatus_Reopen_WithoutReason_IsBlocked()
        {
            Incident incident = MakeIncident("Resolved", _staffA.UserId);

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _service.ChangeStatus(incident.IncidentId, new StatusRequest { Status = "Investigating", Reason = "   " }, _staffA));

            Assert.That(ex!.StatusCode, Is.EqualTo(400));
            Assert.That(ex.Code, Is.EqualTo("VALIDATION_ERROR"));
            Assert.That(_db.Incidents.Find(incident.IncidentId)!.Status, Is.EqualTo("Resolved"));
        }

        [Test]
        public void ChangeStatus_Reopen_WithReason_Works()
        {
            Incident incident = MakeIncident("Resolved", _staffA.UserId);

            StatusResponse result = _service.ChangeStatus(incident.IncidentId,
                new StatusRequest { Status = "Investigating", Reason = "Problem came back" }, _admin);

            Assert.That(result.Status, Is.EqualTo("Investigating"));
        }

        [Test]
        public void ChangeStatus_DirectlyToClosed_IsBlocked()
        {
            Incident incident = MakeIncident("Resolved", _staffA.UserId);

            // even the administrator can't close from this endpoint
            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _service.ChangeStatus(incident.IncidentId, new StatusRequest { Status = "Closed" }, _admin));

            AssertError(ex, 403, "FORBIDDEN", "Only an Administrator can close an incident.");
            Assert.That(_db.Incidents.Find(incident.IncidentId)!.Status, Is.EqualTo("Resolved"));
        }

        // ---------- FR-006: resolution ----------

        [Test]
        public void SaveResolution_ValidData_IsSaved()
        {
            Incident incident = MakeIncident("Investigating", _staffA.UserId);

            ResolutionResponse result = _service.SaveResolution(incident.IncidentId, ValidResolution(), _staffA);

            Assert.That(result.ResolutionSaved, Is.True);
            Incident saved = _db.Incidents.Find(incident.IncidentId)!;
            Assert.That(saved.ResolutionOutcome, Is.EqualTo("Fixed"));
            Assert.That(saved.RootCause, Is.EqualTo("User clicked a look-alike payroll link."));
        }

        [Test]
        public void SaveResolution_InvalidOutcome_IsBlocked()
        {
            Incident incident = MakeIncident("Investigating", _staffA.UserId);
            ResolutionRequest request = ValidResolution();
            request.ResolutionOutcome = "Banana";

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _service.SaveResolution(incident.IncidentId, request, _staffA));

            AssertError(ex, 400, "VALIDATION_ERROR", "Choose a resolution outcome before marking Resolved.");
        }

        [Test]
        public void SaveResolution_BlankRootCause_IsBlocked()
        {
            Incident incident = MakeIncident("Investigating", _staffA.UserId);
            ResolutionRequest request = ValidResolution();
            request.RootCause = "   ";

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _service.SaveResolution(incident.IncidentId, request, _staffA));

            AssertError(ex, 400, "VALIDATION_ERROR", "Enter the resolution details before marking Resolved.");
        }

        [Test]
        public void SaveResolution_EscalatedWithoutEscalatedTo_IsBlocked()
        {
            Incident incident = MakeIncident("Investigating", _staffA.UserId);
            ResolutionRequest request = ValidResolution();
            request.ResolutionOutcome = "Escalated";

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _service.SaveResolution(incident.IncidentId, request, _staffA));

            AssertError(ex, 400, "VALIDATION_ERROR", "Enter who the incident was escalated to.");
        }

        [Test]
        public void SaveResolution_DuplicateOfItself_IsBlocked()
        {
            Incident incident = MakeIncident("Investigating", _staffA.UserId);
            ResolutionRequest request = ValidResolution();
            request.ResolutionOutcome = "Duplicate";
            request.DuplicateOf = incident.IncidentId;

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _service.SaveResolution(incident.IncidentId, request, _staffA));

            Assert.That(ex!.StatusCode, Is.EqualTo(400));
            Assert.That(ex.Code, Is.EqualTo("VALIDATION_ERROR"));
        }

        [Test]
        public void SaveResolution_DuplicateOfMissingIncident_IsBlocked()
        {
            Incident incident = MakeIncident("Investigating", _staffA.UserId);
            ResolutionRequest request = ValidResolution();
            request.ResolutionOutcome = "Duplicate";
            request.DuplicateOf = 9999;

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _service.SaveResolution(incident.IncidentId, request, _staffA));

            Assert.That(ex!.StatusCode, Is.EqualTo(400));
            Assert.That(ex.Code, Is.EqualTo("VALIDATION_ERROR"));
        }

        [Test]
        public void SaveResolution_DuplicateOfRealIncident_IsSaved()
        {
            Incident original = MakeIncident();
            Incident incident = MakeIncident("Investigating", _staffA.UserId);
            ResolutionRequest request = ValidResolution();
            request.ResolutionOutcome = "Duplicate";
            request.DuplicateOf = original.IncidentId;

            _service.SaveResolution(incident.IncidentId, request, _staffA);

            Assert.That(_db.Incidents.Find(incident.IncidentId)!.DuplicateOf, Is.EqualTo(original.IncidentId));
        }

        [Test]
        public void SaveResolution_ByUnassignedItStaff_IsForbidden()
        {
            Incident incident = MakeIncident("Investigating", _staffA.UserId);

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _service.SaveResolution(incident.IncidentId, ValidResolution(), _staffB));

            Assert.That(ex!.StatusCode, Is.EqualTo(403));
            Assert.That(ex.Code, Is.EqualTo("FORBIDDEN"));
        }

        // ---------- Closed incidents are read-only ----------

        [Test]
        public void ClosedIncident_CannotBeReassigned()
        {
            Incident incident = MakeIncident("Closed", _staffA.UserId);

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _service.AssignResponder(incident.IncidentId, new AssignmentRequest { AssignedTo = _staffB.UserId }, _admin));

            AssertError(ex, 403, "FORBIDDEN", "Closed incidents are read-only.");
        }

        [Test]
        public void ClosedIncident_StatusCannotChange()
        {
            Incident incident = MakeIncident("Closed", _staffA.UserId);

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _service.ChangeStatus(incident.IncidentId,
                    new StatusRequest { Status = "Investigating", Reason = "Try to reopen" }, _admin));

            AssertError(ex, 403, "FORBIDDEN", "Closed incidents are read-only.");
        }

        [Test]
        public void ClosedIncident_ResolutionCannotChange()
        {
            Incident incident = MakeIncident("Closed", _staffA.UserId);

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _service.SaveResolution(incident.IncidentId, ValidResolution(), _staffA));

            AssertError(ex, 403, "FORBIDDEN", "Closed incidents are read-only.");
        }
    }
}
