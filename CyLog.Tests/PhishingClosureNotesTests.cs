using System;
using System.Linq;
using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace CyLog.Tests;

[TestFixture]
public class PhishingClosureNotesTests
{
    private SqliteConnection _connection = null!;
    private AppDbContext _db = null!;
    private IncidentHistoryService _history = null!;
    private PhishingService _phishingService = null!;
    private ClosureService _closureService = null!;
    private IncidentNoteService _noteService = null!;

    private User _reporter = null!;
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
        _staff = new User { FullName = "Ana Reyes", Email = "ana@school.edu", Role = "IT Staff", IsActive = true };
        _admin = new User { FullName = "Lea Santos", Email = "lea@school.edu", Role = "Administrator", IsActive = true };
        _db.Users.AddRange(_reporter, _staff, _admin);
        _db.SaveChanges();

        _history = new IncidentHistoryService(_db);
        var notifications = TestNotifications.Create(_db);
        _phishingService = new PhishingService(_db, new PhishingAnalyzer(), _history, notifications);
        _closureService = new ClosureService(_db, _history, notifications);
        _noteService = new IncidentNoteService(_db, _history, notifications);
    }

    [TearDown]
    public void TearDown()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    // =====================================================
    // FR-010: Phishing Analyzer
    // =====================================================

    [Test]
    public void AnalyzeEmail_PhishingSample_ReturnsHighRiskAndSavesMaskedRecord()
    {
        var req = new PhishingAnalyzeRequest
        {
            Sender = "support@paypa1-secure.com",
            Subject = "URGENT: Verify your account now",
            Body = "Dear customer, click http://bit.ly/x1 to verify your password immediately."
        };

        var res = _phishingService.AnalyzeEmail(req, _reporter);

        Assert.That(res.AnalysisId, Is.GreaterThan(0));
        Assert.That(res.RiskLevel, Is.EqualTo("High"));
        Assert.That(res.Indicators, Does.Contain("Urgent wording"));
        Assert.That(res.Indicators, Does.Contain("Shortened link"));
        Assert.That(res.Disclaimer, Does.Contain("Guidance only"));

        var saved = _db.PhishingAnalyses.Single();
        Assert.That(saved.EmailExcerpt, Does.Contain("***@paypa1-secure.com"));
        Assert.That(saved.EmailExcerpt, Does.Not.Contain("support@paypa1-secure.com"));
    }

    [Test]
    public void AnalyzeEmail_EmptyBody_ThrowsValidationError()
    {
        var req = new PhishingAnalyzeRequest { Body = "hi" };
        var ex = Assert.Throws<IncidentLifecycleException>(() => _phishingService.AnalyzeEmail(req, _reporter));

        Assert.That(ex!.StatusCode, Is.EqualTo(400));
        Assert.That(ex.Message, Is.EqualTo("Paste the full email text to analyze."));
    }

    // =====================================================
    // FR-015: Confirm / Dismiss Possible Phishing Label
    // =====================================================

    [Test]
    public void ReviewPhishingLabel_ConfirmAndDismiss_UpdatesAndLogsHistory()
    {
        var incident = new Incident
        {
            IncidentDate = DateTime.UtcNow,
            Description = "Suspicious email",
            Type = "Other",
            Severity = "Medium",
            Status = "Open",
            ReportedBy = _reporter.UserId,
            PhishingLabel = "Possible Phishing",
            PhishingReview = "Unreviewed"
        };
        _db.Incidents.Add(incident);
        _db.SaveChanges();

        var res = _phishingService.ReviewPhishingLabel(incident.IncidentId, new PhishingReviewRequest { Review = "Confirmed" }, _staff);

        Assert.That(res.PhishingReview, Is.EqualTo("Confirmed"));
        // BR-8: Type and Status must remain untouched.
        var reloaded = _db.Incidents.Single(i => i.IncidentId == incident.IncidentId);
        Assert.That(reloaded.Type, Is.EqualTo("Other"));
        Assert.That(reloaded.Status, Is.EqualTo("Open"));

        var historyRow = _db.IncidentHistories.Single();
        Assert.That(historyRow.FieldChanged, Is.EqualTo("phishing_review"));
        Assert.That(historyRow.NewValue, Is.EqualTo("Confirmed"));
        Assert.That(historyRow.ChangedBy, Is.EqualTo(_staff.UserId));
        Assert.That(_db.Notifications.Single().UserId, Is.EqualTo(_reporter.UserId));
    }

    // =====================================================
    // FR-013: Closure Review
    // =====================================================

    [Test]
    public void ReviewClosure_AdminApprovesAfterReporterConfirmed_ClosesIncident()
    {
        var incident = new Incident
        {
            IncidentDate = DateTime.UtcNow,
            Description = "Phishing report",
            Type = "Phishing",
            Severity = "High",
            Status = "Resolved",
            ReportedBy = _reporter.UserId,
            AssignedTo = _staff.UserId,
            ResolutionOutcome = "Fixed",
            ReporterFeedback = "Fixed"
        };
        _db.Incidents.Add(incident);
        _db.SaveChanges();

        var res = _closureService.ReviewClosure(
            incident.IncidentId,
            new ClosureReviewRequest { Decision = "approve", ClosureNote = "Verified with reporter." },
            _admin
        );

        Assert.That(res.Status, Is.EqualTo("Closed"));
        Assert.That(res.ClosedBy, Is.EqualTo(_admin.UserId));
        Assert.That(res.SelfClosed, Is.False);
    }

    [Test]
    public void ReviewClosure_StaffTriesToClose_ThrowsForbidden()
    {
        var incident = new Incident
        {
            IncidentDate = DateTime.UtcNow,
            Description = "Test",
            Type = "Other",
            Severity = "Low",
            Status = "Resolved",
            ReportedBy = _reporter.UserId,
            AssignedTo = _staff.UserId,
            ResolutionOutcome = "False Alarm"
        };
        _db.Incidents.Add(incident);
        _db.SaveChanges();

        var ex = Assert.Throws<IncidentLifecycleException>(() =>
            _closureService.ReviewClosure(incident.IncidentId, new ClosureReviewRequest { Decision = "approve" }, _staff));

        Assert.That(ex!.StatusCode, Is.EqualTo(403));
        Assert.That(ex.Message, Is.EqualTo("Only an Administrator can close an incident."));
    }

    [Test]
    public void ReviewClosure_OnlyAdminSelfCloses_RequiresClosureNoteAndMarksSelfClosed()
    {
        var incident = new Incident
        {
            IncidentDate = DateTime.UtcNow,
            Description = "Admin handled this",
            Type = "Malware",
            Severity = "High",
            Status = "Resolved",
            ReportedBy = _reporter.UserId,
            AssignedTo = _admin.UserId,
            ResolutionOutcome = "False Alarm"
        };
        _db.Incidents.Add(incident);
        _db.SaveChanges();

        // Missing closure note must fail.
        var ex = Assert.Throws<IncidentLifecycleException>(() =>
            _closureService.ReviewClosure(incident.IncidentId, new ClosureReviewRequest { Decision = "approve" }, _admin));
        Assert.That(ex!.StatusCode, Is.EqualTo(400));

        // With closure note, single Admin can self-close.
        var res = _closureService.ReviewClosure(
            incident.IncidentId,
            new ClosureReviewRequest { Decision = "approve", ClosureNote = "Only admin available; verified clean." },
            _admin
        );

        Assert.That(res.Status, Is.EqualTo("Closed"));
        Assert.That(res.SelfClosed, Is.True);
        Assert.That(_db.IncidentHistories.Any(h => h.FieldChanged == "self_closed" && h.NewValue == "true" && h.ChangedBy == _admin.UserId), Is.True);
    }

    [Test]
    public void ReviewClosure_ReturnWithoutReason_IsBlocked_WithReason_ReturnsToInvestigating()
    {
        var incident = new Incident
        {
            IncidentDate = DateTime.UtcNow,
            Description = "Needs more info",
            Type = "Other",
            Severity = "Medium",
            Status = "Resolved",
            ReportedBy = _reporter.UserId,
            AssignedTo = _staff.UserId,
            ResolutionOutcome = "Fixed",
            ReporterFeedback = "Fixed"
        };
        _db.Incidents.Add(incident);
        _db.SaveChanges();

        var ex = Assert.Throws<IncidentLifecycleException>(() =>
            _closureService.ReviewClosure(incident.IncidentId, new ClosureReviewRequest { Decision = "return" }, _admin));
        Assert.That(ex!.StatusCode, Is.EqualTo(400));

        var res = _closureService.ReviewClosure(
            incident.IncidentId,
            new ClosureReviewRequest { Decision = "return", Reason = "Root cause is not explained." },
            _admin
        );

        Assert.That(res.Status, Is.EqualTo("Investigating"));
    }

    // =====================================================
    // FR-016: Incident Notes
    // =====================================================

    [Test]
    public void AddAndGetNotes_AssignedResponderCanAdd_AndNotesAreReadOnly()
    {
        var incident = new Incident
        {
            IncidentDate = DateTime.UtcNow,
            Description = "Phishing investigation",
            Type = "Phishing",
            Severity = "Medium",
            Status = "Investigating",
            ReportedBy = _reporter.UserId,
            AssignedTo = _staff.UserId
        };
        _db.Incidents.Add(incident);
        _db.SaveChanges();

        var created = _noteService.AddNote(incident.IncidentId, new CreateNoteRequest { NoteText = "Blocked sender at mail filter." }, _staff);
        Assert.That(created.NoteId, Is.GreaterThan(0));
        Assert.That(created.AuthorId, Is.EqualTo(_staff.UserId));

        var timeline = _noteService.GetNotes(incident.IncidentId, _staff);
        Assert.That(timeline.Items.Count, Is.EqualTo(1));
        Assert.That(timeline.Items[0].AuthorName, Is.EqualTo("Ana Reyes"));
        Assert.That(timeline.Items[0].NoteText, Is.EqualTo("Blocked sender at mail filter."));

        // Notes cannot be edited after saving.
        var note = _db.IncidentNotes.Single();
        note.NoteText = "Tampered text";
        Assert.Throws<InvalidOperationException>(() => _db.SaveChanges());
    }
}
