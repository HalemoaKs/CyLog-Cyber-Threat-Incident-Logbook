using System;
using System.Collections.Generic;
using System.Linq;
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
    [TestFixture]
    public class ReporterFeedbackTests
    {
        private SqliteConnection _connection = null!;
        private AppDbContext _db = null!;
        private IncidentHistoryService _historyService = null!;
        private IncidentNoteService _noteService = null!;
        private IncidentLifecycleService _lifecycleService = null!;
        private ClosureService _closureService = null!;
        private ReporterFeedbackService _feedbackService = null!;

        private User _reporter = null!;
        private User _otherReporter = null!;
        private User _inactiveReporter = null!;
        private User _staff = null!;
        private User _admin = null!;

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

            _reporter = new User { FullName = "Mark Cruz", Email = "mark@school.edu", Role = "Reporter", IsActive = true };
            _otherReporter = new User { FullName = "Jules Diaz", Email = "jules@school.edu", Role = "Reporter", IsActive = true };
            _inactiveReporter = new User { FullName = "Old Reporter", Email = "old@school.edu", Role = "Reporter", IsActive = false };
            _staff = new User { FullName = "Ana Reyes", Email = "ana@school.edu", Role = "IT Staff", IsActive = true };
            _admin = new User { FullName = "Lea Santos", Email = "lea@school.edu", Role = "Administrator", IsActive = true };
            _db.Users.AddRange(_reporter, _otherReporter, _inactiveReporter, _staff, _admin);
            _db.SaveChanges();

            _historyService = new IncidentHistoryService(_db);
            var notifications = new NotificationService(
                _db,
                new ConfigurationBuilder().Build(),
                NullLogger<NotificationService>.Instance);
            _noteService = new IncidentNoteService(_db, _historyService, notifications);
            _lifecycleService = new IncidentLifecycleService(_db, _historyService, notifications);
            _closureService = new ClosureService(_db, _historyService, notifications);
            _feedbackService = new ReporterFeedbackService(_db, _historyService, notifications);
        }

        [TearDown]
        public void TearDown()
        {
            _db.Dispose();
            _connection.Dispose();
        }

        private Incident MakeResolvedIncident(string outcome = "Fixed", int? reportedBy = null, int? assignedTo = null, string status = "Resolved")
        {
            Incident incident = new Incident
            {
                IncidentDate = DateTime.UtcNow.AddDays(-1),
                Description = "Suspicious payroll email received.",
                Type = "Phishing",
                Severity = "High",
                Status = status,
                ReportedBy = reportedBy ?? _reporter.UserId,
                AssignedTo = assignedTo ?? _staff.UserId,
                ResolutionOutcome = outcome,
                ResolutionSummary = "Confirmed phishing and blocked sender.",
                ActionTaken = "Blocked domain and reset password.",
                RootCause = "User clicked look-alike link."
            };

            if (outcome == "Escalated")
            {
                incident.EscalatedTo = "ISP Security Team";
            }

            _db.Incidents.Add(incident);
            _db.SaveChanges();
            return incident;
        }

        // =====================================================
        // Auth, Role & Ownership Checks (FSD Section 4 & 7)
        // =====================================================

        [Test]
        public void SubmitFeedback_Unauthenticated_Throws401()
        {
            Incident incident = MakeResolvedIncident();

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _feedbackService.SubmitFeedback(incident.IncidentId, new ReporterFeedbackRequest { Answer = "Fixed" }, null));

            Assert.That(ex!.StatusCode, Is.EqualTo(401));
            Assert.That(ex.Code, Is.EqualTo("UNAUTHENTICATED"));
        }

        [Test]
        public void SubmitFeedback_InactiveReporter_Throws403()
        {
            Incident incident = MakeResolvedIncident(reportedBy: _inactiveReporter.UserId);

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _feedbackService.SubmitFeedback(incident.IncidentId, new ReporterFeedbackRequest { Answer = "Fixed" }, _inactiveReporter));

            Assert.That(ex!.StatusCode, Is.EqualTo(403));
            Assert.That(ex.Code, Is.EqualTo("FORBIDDEN"));
        }

        [Test]
        public void SubmitFeedback_StaffAndAdminCannotAnswerForAnotherUser()
        {
            Incident staffReported = MakeResolvedIncident(reportedBy: _staff.UserId);
            Incident adminReported = MakeResolvedIncident(reportedBy: _admin.UserId);

            var staffEx = Assert.Throws<IncidentLifecycleException>(() =>
                _feedbackService.SubmitFeedback(adminReported.IncidentId, new ReporterFeedbackRequest { Answer = "Fixed" }, _staff));
            Assert.That(staffEx!.StatusCode, Is.EqualTo(403));
            Assert.That(staffEx.Code, Is.EqualTo("FORBIDDEN"));

            var adminEx = Assert.Throws<IncidentLifecycleException>(() =>
                _feedbackService.SubmitFeedback(staffReported.IncidentId, new ReporterFeedbackRequest { Answer = "Fixed" }, _admin));
            Assert.That(adminEx!.StatusCode, Is.EqualTo(403));
            Assert.That(adminEx.Code, Is.EqualTo("FORBIDDEN"));
        }

        [Test]
        public void SubmitFeedback_StaffAndAdminCanAnswerOwnReports()
        {
            foreach (var owner in new[] { _staff, _admin })
            {
                var incident = MakeResolvedIncident(reportedBy: owner.UserId);
                _feedbackService.SubmitFeedback(incident.IncidentId, new ReporterFeedbackRequest { Answer = "Fixed" }, owner);
                Assert.That(incident.ReporterFeedback, Is.EqualTo("Fixed"));
                Assert.That(_db.IncidentHistories.Single(h => h.IncidentId == incident.IncidentId).ChangedBy, Is.EqualTo(owner.UserId));
            }
        }

        [Test]
        public void SubmitFeedback_DifferentReporter_Throws403()
        {
            Incident incident = MakeResolvedIncident(reportedBy: _reporter.UserId);

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _feedbackService.SubmitFeedback(incident.IncidentId, new ReporterFeedbackRequest { Answer = "Fixed" }, _otherReporter));

            Assert.That(ex!.StatusCode, Is.EqualTo(403));
            Assert.That(ex.Code, Is.EqualTo("FORBIDDEN"));
        }

        [Test]
        public void SubmitFeedback_MissingIncident_Throws404()
        {
            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _feedbackService.SubmitFeedback(99999, new ReporterFeedbackRequest { Answer = "Fixed" }, _reporter));

            Assert.That(ex!.StatusCode, Is.EqualTo(404));
            Assert.That(ex.Code, Is.EqualTo("NOT_FOUND"));
        }

        // =====================================================
        // Status & Validation Checks (BR-5, UC8, FR-014)
        // =====================================================

        [Test]
        public void SubmitFeedback_ClosedIncident_Throws403ReadOnly()
        {
            Incident incident = MakeResolvedIncident(status: "Closed");

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _feedbackService.SubmitFeedback(incident.IncidentId, new ReporterFeedbackRequest { Answer = "Fixed" }, _reporter));

            Assert.That(ex!.StatusCode, Is.EqualTo(403));
            Assert.That(ex.Code, Is.EqualTo("FORBIDDEN"));
            Assert.That(ex.Message, Is.EqualTo("Closed incidents are read-only."));
        }

        [Test]
        public void SubmitFeedback_OpenOrInvestigatingIncident_Throws400()
        {
            Incident openIncident = MakeResolvedIncident(status: "Open");
            Incident investigatingIncident = MakeResolvedIncident(status: "Investigating");

            var openEx = Assert.Throws<IncidentLifecycleException>(() =>
                _feedbackService.SubmitFeedback(openIncident.IncidentId, new ReporterFeedbackRequest { Answer = "Fixed" }, _reporter));
            Assert.That(openEx!.StatusCode, Is.EqualTo(400));
            Assert.That(openEx.Code, Is.EqualTo("VALIDATION_ERROR"));

            var invEx = Assert.Throws<IncidentLifecycleException>(() =>
                _feedbackService.SubmitFeedback(investigatingIncident.IncidentId, new ReporterFeedbackRequest { Answer = "Fixed" }, _reporter));
            Assert.That(invEx!.StatusCode, Is.EqualTo(400));
            Assert.That(invEx.Code, Is.EqualTo("VALIDATION_ERROR"));
        }

        [Test]
        public void SubmitFeedback_MissingOrInvalidAnswerForFixedOutcome_Throws400()
        {
            Incident incident = MakeResolvedIncident("Fixed");

            var missingEx = Assert.Throws<IncidentLifecycleException>(() =>
                _feedbackService.SubmitFeedback(incident.IncidentId, new ReporterFeedbackRequest { Answer = "" }, _reporter));
            Assert.That(missingEx!.StatusCode, Is.EqualTo(400));
            Assert.That(missingEx.Field, Is.EqualTo("answer"));

            var invalidEx = Assert.Throws<IncidentLifecycleException>(() =>
                _feedbackService.SubmitFeedback(incident.IncidentId, new ReporterFeedbackRequest { Answer = "Maybe" }, _reporter));
            Assert.That(invalidEx!.StatusCode, Is.EqualTo(400));
            Assert.That(invalidEx.Field, Is.EqualTo("answer"));
        }

        // =====================================================
        // Core FR-014 / BR-11 Behavior: Fixed & Not Fixed
        // =====================================================

        [Test]
        public void SubmitFeedback_FixedAnswer_SavesFeedbackLogsHistoryAndAllowsAdminClosure()
        {
            Incident incident = MakeResolvedIncident("Fixed");

            ReporterFeedbackResponse res = _feedbackService.SubmitFeedback(
                incident.IncidentId,
                new ReporterFeedbackRequest { Answer = "fixed", Comment = "Issue is gone, thanks!" },
                _reporter
            );

            Assert.That(res.IncidentId, Is.EqualTo(incident.IncidentId));
            Assert.That(res.ReporterFeedback, Is.EqualTo("Fixed"));

            Incident reloaded = _db.Incidents.Single(i => i.IncidentId == incident.IncidentId);
            Assert.That(reloaded.ReporterFeedback, Is.EqualTo("Fixed"));
            Assert.That(reloaded.Status, Is.EqualTo("Resolved"));

            // Audit history recorded reporter_feedback change by reporter.
            IncidentHistory historyRow = _db.IncidentHistories.Single();
            Assert.That(historyRow.FieldChanged, Is.EqualTo("reporter_feedback"));
            Assert.That(historyRow.NewValue, Is.EqualTo("Fixed"));
            Assert.That(historyRow.ChangedBy, Is.EqualTo(_reporter.UserId));

            // Optional comment added to incident_notes and visible in notes timeline.
            NoteListResponse notes = _noteService.GetNotes(incident.IncidentId, _staff);
            Assert.That(notes.Items.Count, Is.EqualTo(1));
            Assert.That(notes.Items[0].AuthorId, Is.EqualTo(_reporter.UserId));
            Assert.That(notes.Items[0].NoteText, Is.EqualTo("Issue is gone, thanks!"));

            // Administrator can now approve closure (FR-013 + BR-11).
            ClosureReviewResponse closed = _closureService.ReviewClosure(
                incident.IncidentId,
                new ClosureReviewRequest { Decision = "approve", ClosureNote = "Reporter confirmed fixed." },
                _admin
            );
            Assert.That(closed.Status, Is.EqualTo("Closed"));
        }

        [Test]
        public void SubmitFeedback_NotFixedAnswer_ReturnsToInvestigating_NotifiesResponder_AddsNote_LogsReporterHistory()
        {
            Incident incident = MakeResolvedIncident("Fixed");

            ReporterFeedbackResponse res = _feedbackService.SubmitFeedback(
                incident.IncidentId,
                new ReporterFeedbackRequest { Answer = "NOT FIXED", Comment = "I still get the same email." },
                _reporter
            );

            Assert.That(res.IncidentId, Is.EqualTo(incident.IncidentId));
            Assert.That(res.ReporterFeedback, Is.EqualTo("Not fixed"));

            // Incident automatically returns to Investigating.
            Incident reloaded = _db.Incidents.Single(i => i.IncidentId == incident.IncidentId);
            Assert.That(reloaded.Status, Is.EqualTo("Investigating"));
            Assert.That(reloaded.ReporterFeedback, Is.EqualTo("Not fixed"));

            // Comment saved to incident_notes with reporter as author.
            IncidentNote note = _db.IncidentNotes.Single();
            Assert.That(note.IncidentId, Is.EqualTo(incident.IncidentId));
            Assert.That(note.AuthorId, Is.EqualTo(_reporter.UserId));
            Assert.That(note.NoteText, Is.EqualTo("I still get the same email."));

            // Audit history contains reporter_feedback (by reporter) AND status return (by reporter).
            List<IncidentHistory> historyRows = _db.IncidentHistories
                .Where(h => h.IncidentId == incident.IncidentId)
                .OrderBy(h => h.HistoryId)
                .ToList();

            Assert.That(historyRows.Count, Is.EqualTo(2));

            IncidentHistory feedbackHistory = historyRows.Single(h => h.FieldChanged == "reporter_feedback");
            Assert.That(feedbackHistory.NewValue, Is.EqualTo("Not fixed"));
            Assert.That(feedbackHistory.ChangedBy, Is.EqualTo(_reporter.UserId));

            IncidentHistory statusHistory = historyRows.Single(h => h.FieldChanged == "status");
            Assert.That(statusHistory.OldValue, Is.EqualTo("Resolved"));
            Assert.That(statusHistory.NewValue, Is.EqualTo("Investigating"));
            Assert.That(statusHistory.ChangedBy, Is.EqualTo(_reporter.UserId));

            // Assigned responder is notified.
            var notifications = _db.Notifications.AsNoTracking().ToList();
            Assert.That(notifications.Count, Is.EqualTo(1));
            Assert.That(notifications[0].UserId, Is.EqualTo(_staff.UserId));
            Assert.That(notifications[0].IncidentId, Is.EqualTo(incident.IncidentId));
            Assert.That(notifications[0].Message, Does.Contain("Not fixed"));
            Assert.That(notifications[0].Message, Does.Contain("I still get the same email."));
        }

        [Test]
        public void SubmitFeedback_NotFixedWithoutComment_ReturnsToInvestigatingWithoutAddingEmptyNote()
        {
            Incident incident = MakeResolvedIncident("Mitigated");

            ReporterFeedbackResponse res = _feedbackService.SubmitFeedback(
                incident.IncidentId,
                new ReporterFeedbackRequest { Answer = "Not fixed" },
                _reporter
            );

            Assert.That(res.ReporterFeedback, Is.EqualTo("Not fixed"));
            Assert.That(_db.Incidents.Single(i => i.IncidentId == incident.IncidentId).Status, Is.EqualTo("Investigating"));
            Assert.That(_db.IncidentNotes.Count(), Is.EqualTo(0));
            var notifications = _db.Notifications.AsNoTracking().ToList();
            Assert.That(notifications.Count, Is.EqualTo(1));
        }

        // =====================================================
        // Informational Outcomes (False Alarm, Duplicate, Accepted Risk)
        // =====================================================

        [Test]
        public void SubmitFeedback_FalseAlarmCommentOnly_SavesNoteWithoutRequiringAnswer()
        {
            Incident incident = MakeResolvedIncident("False Alarm");

            ReporterFeedbackResponse res = _feedbackService.SubmitFeedback(
                incident.IncidentId,
                new ReporterFeedbackRequest { Comment = "Understood, thanks for checking." },
                _reporter
            );

            Assert.That(res.IncidentId, Is.EqualTo(incident.IncidentId));
            Assert.That(res.ReporterFeedback, Is.EqualTo("Not asked"));

            Incident reloaded = _db.Incidents.Single(i => i.IncidentId == incident.IncidentId);
            Assert.That(reloaded.Status, Is.EqualTo("Resolved"));

            IncidentNote note = _db.IncidentNotes.Single();
            Assert.That(note.AuthorId, Is.EqualTo(_reporter.UserId));
            Assert.That(note.NoteText, Is.EqualTo("Understood, thanks for checking."));
        }

        [Test]
        public void SubmitFeedback_FalseAlarmEmptyAnswerAndComment_Throws400()
        {
            Incident incident = MakeResolvedIncident("False Alarm");

            var ex = Assert.Throws<IncidentLifecycleException>(() =>
                _feedbackService.SubmitFeedback(incident.IncidentId, new ReporterFeedbackRequest(), _reporter));

            Assert.That(ex!.StatusCode, Is.EqualTo(400));
            Assert.That(ex.Code, Is.EqualTo("VALIDATION_ERROR"));
        }

        // =====================================================
        // FSD Section 10 & BR-11 Closure Integration Scenarios
        // =====================================================

        [Test]
        public void ClosureIntegration_FixedMitigatedEscalatedWithoutReporterAnswer_BlockedBefore3Days()
        {
            string[] outcomes = { "Fixed", "Mitigated", "Escalated" };
            foreach (string outcome in outcomes)
            {
                Assert.That(ReporterFeedbackService.RequiresConfirmation(outcome), Is.True);

                Incident incident = MakeResolvedIncident(outcome);

                var ex = Assert.Throws<IncidentLifecycleException>(() =>
                    _closureService.ReviewClosure(incident.IncidentId, new ClosureReviewRequest { Decision = "approve" }, _admin));

                Assert.That(ex!.StatusCode, Is.EqualTo(400));
                Assert.That(ex.Message, Is.EqualTo("Waiting for the reporter to confirm the fix, or for 3 days to pass."));
            }
        }

        [Test]
        public void ClosureIntegration_FalseAlarmDuplicateAcceptedRisk_AllowedWithoutReporterAnswer()
        {
            Incident original = MakeResolvedIncident("Fixed");
            string[] outcomes = { "False Alarm", "Duplicate", "Accepted Risk" };

            foreach (string outcome in outcomes)
            {
                Assert.That(ReporterFeedbackService.RequiresConfirmation(outcome), Is.False);
                Assert.That(ReporterFeedbackService.IsInformationalOutcome(outcome), Is.True);

                Incident incident = MakeResolvedIncident(outcome);
                if (outcome == "Duplicate")
                {
                    incident.DuplicateOf = original.IncidentId;
                    _db.SaveChanges();
                }

                ClosureReviewResponse closed = _closureService.ReviewClosure(
                    incident.IncidentId,
                    new ClosureReviewRequest { Decision = "approve" },
                    _admin
                );

                Assert.That(closed.Status, Is.EqualTo("Closed"));
            }
        }

        [Test]
        public void ClosureIntegration_After3DaysOrDeactivatedReporter_MarksNoResponseAndAllowsClosure()
        {
            // Case 1: 3+ days elapsed without reporter response.
            Incident staleIncident = MakeResolvedIncident("Fixed");
            string fourDaysAgo = DateTime.UtcNow.AddDays(-4).ToString("yyyy-MM-dd HH:mm:ss");
            _db.Database.ExecuteSqlRaw("UPDATE incidents SET updated_at = {0} WHERE incident_id = {1}", fourDaysAgo, staleIncident.IncidentId);
            _db.ChangeTracker.Clear();

            ClosureReviewResponse staleClosed = _closureService.ReviewClosure(
                staleIncident.IncidentId,
                new ClosureReviewRequest { Decision = "approve" },
                _admin
            );
            Assert.That(staleClosed.Status, Is.EqualTo("Closed"));
            Assert.That(_db.Incidents.Single(i => i.IncidentId == staleIncident.IncidentId).ReporterFeedback, Is.EqualTo("No response"));

            // Case 2: Reporter account deactivated (FSD Section 8 edge case).
            Incident deactivatedReporterIncident = MakeResolvedIncident("Escalated", reportedBy: _inactiveReporter.UserId);
            ClosureReviewResponse deactivatedClosed = _closureService.ReviewClosure(
                deactivatedReporterIncident.IncidentId,
                new ClosureReviewRequest { Decision = "approve" },
                _admin
            );
            Assert.That(deactivatedClosed.Status, Is.EqualTo("Closed"));
            Assert.That(_db.Incidents.Single(i => i.IncidentId == deactivatedReporterIncident.IncidentId).ReporterFeedback, Is.EqualTo("No response"));
        }

        [Test]
        public void FullLoop_NotFixedReturnsToInvestigating_ThenReResolved_ThenConfirmedFixed_ThenClosed()
        {
            Incident incident = MakeResolvedIncident("Fixed");

            // Step 1: Reporter says Not fixed -> automatically returns to Investigating.
            _feedbackService.SubmitFeedback(
                incident.IncidentId,
                new ReporterFeedbackRequest { Answer = "Not fixed", Comment = "Phishing link still reachable." },
                _reporter
            );
            Assert.That(_db.Incidents.Single(i => i.IncidentId == incident.IncidentId).Status, Is.EqualTo("Investigating"));

            // Step 2: Responder re-resolves the incident (FR-005).
            _lifecycleService.ChangeStatus(incident.IncidentId, new StatusRequest { Status = "Resolved" }, _staff);
            Assert.That(_db.Incidents.Single(i => i.IncidentId == incident.IncidentId).Status, Is.EqualTo("Resolved"));

            // Step 3: Admin is still blocked until reporter answers Fixed.
            var blocked = Assert.Throws<IncidentLifecycleException>(() =>
                _closureService.ReviewClosure(incident.IncidentId, new ClosureReviewRequest { Decision = "approve" }, _admin));
            Assert.That(blocked!.StatusCode, Is.EqualTo(400));

            // Step 4: Reporter confirms Fixed.
            ReporterFeedbackResponse confirmed = _feedbackService.SubmitFeedback(
                incident.IncidentId,
                new ReporterFeedbackRequest { Answer = "Fixed", Comment = "Blocked now." },
                _reporter
            );
            Assert.That(confirmed.ReporterFeedback, Is.EqualTo("Fixed"));

            // Step 5: Admin approves closure.
            ClosureReviewResponse closed = _closureService.ReviewClosure(
                incident.IncidentId,
                new ClosureReviewRequest { Decision = "approve", ClosureNote = "Verified after second fix." },
                _admin
            );
            Assert.That(closed.Status, Is.EqualTo("Closed"));
            Assert.That(closed.ClosedBy, Is.EqualTo(_admin.UserId));
        }
    }
}
