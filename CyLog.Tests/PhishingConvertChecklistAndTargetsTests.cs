using CyLog.Controllers;
using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace CyLog.Tests;

[TestFixture]
public class PhishingConvertChecklistAndTargetsTests
{
    private SqliteConnection _connection = null!;
    private AppDbContext _db = null!;
    private IncidentHistoryService _history = null!;
    private NotificationService _notifications = null!;
    private ResponseTargetCalculator _targets = null!;
    private ChecklistService _checklist = null!;
    private PhishingService _phishing = null!;
    private IncidentService _incidents = null!;
    private IncidentLifecycleService _lifecycle = null!;
    private ClosureService _closure = null!;
    private IncidentListService _list = null!;
    private IncidentExportService _export = null!;

    private User _reporter = null!;
    private User _otherReporter = null!;
    private User _staff = null!;
    private User _otherStaff = null!;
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
        _staff = new User { FullName = "Ana Reyes", Email = "ana@school.edu", Role = "IT Staff", IsActive = true };
        _otherStaff = new User { FullName = "Ben Lim", Email = "ben@school.edu", Role = "IT Staff", IsActive = true };
        _admin = new User { FullName = "Lea Santos", Email = "lea@school.edu", Role = "Administrator", IsActive = true };
        _db.Users.AddRange(_reporter, _otherReporter, _staff, _otherStaff, _admin);
        _db.SaveChanges();

        _history = new IncidentHistoryService(_db);
        _notifications = new NotificationService(
            _db,
            new ConfigurationBuilder().Build(),
            NullLogger<NotificationService>.Instance);
        _targets = new ResponseTargetCalculator(_db);
        _checklist = new ChecklistService(_db, _history);
        _phishing = new PhishingService(_db, new PhishingAnalyzer(), _history, _targets);
        _incidents = new IncidentService(_db, new PhishingAnalyzer(), _history, _targets, _checklist, _notifications);
        _lifecycle = new IncidentLifecycleService(_db, _history, _notifications, _checklist);
        _closure = new ClosureService(_db, _history, _checklist);
        _list = new IncidentListService(_db, _targets, _notifications);
        _export = new IncidentExportService(_db, _list);
    }

    [TearDown]
    public void TearDown()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    // =====================================================
    // FR-011: Standalone Email Checker & Convert to Incident
    // =====================================================

    [Test]
    public void FR011_AnalyzeEmptyOrShortText_Returns400WithExactMessage()
    {
        var exEmpty = Assert.Throws<IncidentLifecycleException>(() =>
            _phishing.AnalyzeEmail(new PhishingAnalyzeRequest { Body = "   " }, _reporter))!;
        Assert.That(exEmpty.StatusCode, Is.EqualTo(400));
        Assert.That(exEmpty.Code, Is.EqualTo("VALIDATION_ERROR"));
        Assert.That(exEmpty.Message, Is.EqualTo("Paste the full email text to analyze."));

        var exShort = Assert.Throws<IncidentLifecycleException>(() =>
            _phishing.AnalyzeEmail(new PhishingAnalyzeRequest { Body = "hi there" }, _reporter))!;
        Assert.That(exShort.StatusCode, Is.EqualTo(400));
        Assert.That(exShort.Message, Is.EqualTo("Paste the full email text to analyze."));
    }

    [Test]
    public void FR011_AnalyzePhishingEmail_ReturnsHighRiskAndDisclaimerAndMasksExcerpt()
    {
        var result = _phishing.AnalyzeEmail(new PhishingAnalyzeRequest
        {
            Sender = "support@paypa1-secure.com",
            Subject = "URGENT: Verify your account now",
            Body = "Dear customer, click http://bit.ly/x1 and enter your password. Contact victim@school.edu."
        }, _reporter);

        Assert.That(result.AnalysisId, Is.GreaterThan(0));
        Assert.That(result.RiskLevel, Is.EqualTo("High"));
        Assert.That(result.Score, Is.GreaterThanOrEqualTo(6));
        Assert.That(result.Indicators, Is.Not.Empty);
        Assert.That(result.Disclaimer, Is.EqualTo("Guidance only. Report anything you are unsure about."));

        var saved = _db.PhishingAnalyses.Single(a => a.AnalysisId == result.AnalysisId);
        Assert.That(saved.EmailExcerpt, Does.Not.Contain("victim@school.edu"));
        Assert.That(saved.EmailExcerpt, Does.Contain("***@school.edu"));
        Assert.That(saved.IncidentId, Is.Null);
    }

    [Test]
    public void FR011_AnalyzeNormalEmail_ReturnsLowRiskAndRemainsConvertible()
    {
        var analyzed = _phishing.AnalyzeEmail(new PhishingAnalyzeRequest
        {
            Sender = "colleague@school.edu",
            Subject = "Meeting notes",
            Body = "Here are the notes from our weekly department sync this morning."
        }, _reporter);

        Assert.That(analyzed.RiskLevel, Is.EqualTo("Low"));
        Assert.That(analyzed.Disclaimer, Is.EqualTo("Guidance only. Report anything you are unsure about."));

        var converted = _phishing.ConvertToIncident(analyzed.AnalysisId, null, _reporter);

        Assert.That(converted.IncidentId, Is.GreaterThan(0));
        Assert.That(converted.Type, Is.EqualTo("Phishing"));
        Assert.That(converted.Severity, Is.EqualTo("Low"));
        Assert.That(converted.Status, Is.EqualTo("Open"));
        Assert.That(converted.PhishingLabel, Is.EqualTo("None"));

        var savedAnalysis = _db.PhishingAnalyses.Single(a => a.AnalysisId == analyzed.AnalysisId);
        Assert.That(savedAnalysis.IncidentId, Is.EqualTo(converted.IncidentId));
    }

    [Test]
    public void FR011_ConvertHighRiskAnalysis_ControllerReturns201AndLinksAnalysisAndHistory()
    {
        var controller = new PhishingController(_phishing, _db);
        controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
        controller.Request.Headers["X-User-Id"] = _reporter.UserId.ToString();

        var analyzed = _phishing.AnalyzeEmail(new PhishingAnalyzeRequest
        {
            Sender = "alerts@micros0ft-login.com",
            Subject = "URGENT action required",
            Body = "Dear user, verify your password immediately at http://tinyurl.com/reset123."
        }, _reporter);
        Assert.That(analyzed.RiskLevel, Is.EqualTo("High"));

        var actionResult = controller.Convert(analyzed.AnalysisId, null) as ObjectResult;
        Assert.That(actionResult, Is.Not.Null);
        Assert.That(actionResult!.StatusCode, Is.EqualTo(201));

        var payload = actionResult.Value as PhishingConvertResponse;
        Assert.That(payload, Is.Not.Null);
        Assert.That(payload!.AnalysisId, Is.EqualTo(analyzed.AnalysisId));
        Assert.That(payload.Type, Is.EqualTo("Phishing"));
        Assert.That(payload.Severity, Is.EqualTo("High"));
        Assert.That(payload.Status, Is.EqualTo("Open"));
        Assert.That(payload.PhishingLabel, Is.EqualTo("Possible Phishing"));
        Assert.That(payload.RespondBy, Is.Not.Null.And.Not.Empty);

        var linked = _db.PhishingAnalyses.Single(a => a.AnalysisId == analyzed.AnalysisId);
        Assert.That(linked.IncidentId, Is.EqualTo(payload.IncidentId));

        var incident = _db.Incidents.Single(i => i.IncidentId == payload.IncidentId);
        Assert.That(incident.PhishingLabel, Is.EqualTo("Possible Phishing"));
        Assert.That(incident.PhishingReview, Is.EqualTo("Unreviewed"));
        Assert.That(incident.RespondBy, Is.EqualTo(incident.CreatedAt.AddHours(4)));

        Assert.That(_db.IncidentHistories.Any(h =>
            h.IncidentId == payload.IncidentId && h.FieldChanged == "phishing_analysis_id"), Is.True);
        Assert.That(_db.IncidentHistories.Any(h =>
            h.IncidentId == payload.IncidentId && h.FieldChanged == "phishing_label" && h.NewValue == "Possible Phishing"), Is.True);
    }

    [Test]
    public void FR011_ConvertValidation_ConflictMissingAndForbiddenChecks()
    {
        var analyzed = _phishing.AnalyzeEmail(new PhishingAnalyzeRequest
        {
            Sender = "alerts@paypa1-help.com",
            Subject = "Urgent",
            Body = "Dear customer, please verify your password immediately via http://bit.ly/abc."
        }, _reporter);

        // Another reporter cannot convert
        var forbidden = Assert.Throws<IncidentLifecycleException>(() =>
            _phishing.ConvertToIncident(analyzed.AnalysisId, null, _otherReporter))!;
        Assert.That(forbidden.StatusCode, Is.EqualTo(403));

        // Missing analysis -> 404
        var notFound = Assert.Throws<IncidentLifecycleException>(() =>
            _phishing.ConvertToIncident(99999, null, _reporter))!;
        Assert.That(notFound.StatusCode, Is.EqualTo(404));

        // Optional severity override allowed
        var converted = _phishing.ConvertToIncident(
            analyzed.AnalysisId,
            new PhishingConvertRequest { Severity = "Critical", Description = "Targeted CEO phishing attempt" },
            _reporter);
        Assert.That(converted.Severity, Is.EqualTo("Critical"));
        Assert.That(converted.Description, Is.EqualTo("Targeted CEO phishing attempt"));

        // Converting a second time -> 409 CONFLICT
        var conflict = Assert.Throws<IncidentLifecycleException>(() =>
            _phishing.ConvertToIncident(analyzed.AnalysisId, null, _reporter))!;
        Assert.That(conflict.StatusCode, Is.EqualTo(409));
        Assert.That(conflict.Code, Is.EqualTo("CONFLICT"));
    }

    // =====================================================
    // FR-017: Response Checklist per Incident Type
    // =====================================================

    [Test]
    public void FR017_AllSevenIncidentTypesHaveFiveToSevenSeededSteps()
    {
        string[] types =
        {
            "Phishing", "Malware", "Unauthorized Access", "Data Loss or Leak",
            "Lost or Stolen Device", "Password Compromise", "Other"
        };

        foreach (string type in types)
        {
            int count = _db.ChecklistTemplates.Count(t => t.IncidentType == type);
            Assert.That(count, Is.InRange(5, 7), $"Expected 5-7 seeded steps for {type}, got {count}");
        }
    }

    [Test]
    public void FR017_AssignResponder_PopulatesChecklist_TickUntickAndAuditHistory()
    {
        var created = _incidents.CreateIncident(new CreateIncidentRequest
        {
            IncidentDate = DateTime.UtcNow.AddHours(8).ToString("yyyy-MM-dd"),
            Description = "Employee password leaked on external site.",
            Type = "Password Compromise",
            Severity = "High"
        }, _reporter);

        // Assign responder -> seeds checklist items
        _lifecycle.AssignResponder(created.IncidentId, new AssignmentRequest { AssignedTo = _staff.UserId }, _admin);

        var checklist = _checklist.GetChecklist(created.IncidentId, _staff);
        Assert.That(checklist.Total, Is.EqualTo(6));
        Assert.That(checklist.Completed, Is.EqualTo(0));
        Assert.That(checklist.Percent, Is.EqualTo(0));

        // Re-assigning should not duplicate checklist rows
        _lifecycle.AssignResponder(created.IncidentId, new AssignmentRequest { AssignedTo = _otherStaff.UserId }, _admin);
        _lifecycle.AssignResponder(created.IncidentId, new AssignmentRequest { AssignedTo = _staff.UserId }, _admin);
        Assert.That(_db.ChecklistItems.Count(c => c.IncidentId == created.IncidentId), Is.EqualTo(6));

        // Tick two steps
        var firstItem = checklist.Items[0];
        var secondItem = checklist.Items[1];
        var tick1 = _checklist.UpdateChecklistItem(created.IncidentId, firstItem.ItemId, new UpdateChecklistItemRequest { IsDone = true }, _staff);
        var tick2 = _checklist.UpdateChecklistItem(created.IncidentId, secondItem.ItemId, new UpdateChecklistItemRequest { IsDone = true }, _staff);

        Assert.That(tick1.IsDone, Is.True);
        Assert.That(tick1.DoneBy, Is.EqualTo(_staff.UserId));
        Assert.That(tick1.DoneAt, Is.Not.Null);
        Assert.That(tick2.IsDone, Is.True);

        var progress = _checklist.GetChecklist(created.IncidentId, _admin);
        Assert.That(progress.Completed, Is.EqualTo(2));
        Assert.That(progress.Percent, Is.EqualTo(33));

        // Untick first step -> clears done_by and done_at
        var untick = _checklist.UpdateChecklistItem(created.IncidentId, firstItem.ItemId, new UpdateChecklistItemRequest { IsDone = false }, _staff);
        Assert.That(untick.IsDone, Is.False);
        Assert.That(untick.DoneBy, Is.Null);
        Assert.That(untick.DoneAt, Is.Null);

        // Audit history recorded for checklist item changes
        Assert.That(_db.IncidentHistories.Count(h =>
            h.IncidentId == created.IncidentId && h.FieldChanged == "checklist_item"), Is.EqualTo(3));
    }

    [Test]
    public void FR017_AccessControl_ClosedIncident_AndUnfinishedStepsDoNotBlockResolved()
    {
        var created = _incidents.CreateIncident(new CreateIncidentRequest
        {
            IncidentDate = DateTime.UtcNow.AddHours(8).ToString("yyyy-MM-dd"),
            Description = "Suspicious login attempt detected.",
            Type = "Password Compromise",
            Severity = "High"
        }, _reporter);

        _lifecycle.AssignResponder(created.IncidentId, new AssignmentRequest { AssignedTo = _staff.UserId }, _admin);
        var checklist = _checklist.GetChecklist(created.IncidentId, _staff);
        int itemId = checklist.Items[0].ItemId;

        // Reporter cannot view or edit checklist
        Assert.That(Assert.Throws<IncidentLifecycleException>(() =>
            _checklist.GetChecklist(created.IncidentId, _reporter))!.StatusCode, Is.EqualTo(403));
        Assert.That(Assert.Throws<IncidentLifecycleException>(() =>
            _checklist.UpdateChecklistItem(created.IncidentId, itemId, new UpdateChecklistItemRequest { IsDone = true }, _reporter))!.StatusCode, Is.EqualTo(403));

        // Unassigned IT Staff cannot edit checklist
        Assert.That(Assert.Throws<IncidentLifecycleException>(() =>
            _checklist.UpdateChecklistItem(created.IncidentId, itemId, new UpdateChecklistItemRequest { IsDone = true }, _otherStaff))!.StatusCode, Is.EqualTo(403));

        // Unfinished checklist items do NOT block Resolved
        _lifecycle.ChangeStatus(created.IncidentId, new StatusRequest { Status = "Investigating" }, _staff);
        _lifecycle.SaveResolution(created.IncidentId, new ResolutionRequest
        {
            ResolutionOutcome = "False Alarm",
            ResolutionSummary = "Authorized login by user traveling abroad.",
            ActionTaken = "Verified sign-in with employee.",
            RootCause = "Travel IP triggered alert."
        }, _staff);
        var resolved = _lifecycle.ChangeStatus(created.IncidentId, new StatusRequest { Status = "Resolved" }, _staff);
        Assert.That(resolved.Status, Is.EqualTo("Resolved"));

        // Detail exposes incomplete checklist to Admin, hides from Reporter
        var adminDetail = _incidents.GetIncidentById(created.IncidentId, _admin);
        Assert.That(adminDetail.Checklist, Is.Not.Null);
        Assert.That(adminDetail.Checklist!.Completed, Is.EqualTo(0));
        Assert.That(adminDetail.Checklist.IncompleteItems.Count, Is.EqualTo(6));

        var reporterDetail = _incidents.GetIncidentById(created.IncidentId, _reporter);
        Assert.That(reporterDetail.Checklist, Is.Null);

        // Closure review succeeds and exposes incomplete checklist to Admin
        var closed = _closure.ReviewClosure(created.IncidentId, new ClosureReviewRequest
        {
            Decision = "approve",
            ClosureNote = "Closing false alarm."
        }, _admin);
        Assert.That(closed.Status, Is.EqualTo("Closed"));
        Assert.That(closed.Checklist, Is.Not.Null);
        Assert.That(closed.Checklist!.IncompleteItems.Count, Is.EqualTo(6));

        // Closed incident blocks checklist edits (BR-5)
        var closedEdit = Assert.Throws<IncidentLifecycleException>(() =>
            _checklist.UpdateChecklistItem(created.IncidentId, itemId, new UpdateChecklistItemRequest { IsDone = true }, _admin))!;
        Assert.That(closedEdit.StatusCode, Is.EqualTo(403));
        Assert.That(closedEdit.Message, Is.EqualTo("Closed incidents are read-only."));
    }

    // =====================================================
    // FR-019: Response Targets & Overdue Tracking/Filtering
    // =====================================================

    [Test]
    public void FR019_DefaultTargetsSeeded_AndRespondByCalculatedOnCreate()
    {
        var targets = _targets.GetTargets(_staff);
        var map = targets.Targets.ToDictionary(t => t.Severity, t => t.HoursToStart);
        Assert.That(map["Critical"], Is.EqualTo(1));
        Assert.That(map["High"], Is.EqualTo(4));
        Assert.That(map["Medium"], Is.EqualTo(24));
        Assert.That(map["Low"], Is.EqualTo(72));

        var now = new DateTime(2026, 12, 24, 2, 0, 0, DateTimeKind.Utc);
        var created = _incidents.CreateIncident(new CreateIncidentRequest
        {
            IncidentDate = "2026-12-24",
            Description = "Ransomware warning popped up.",
            Type = "Malware",
            Severity = "High"
        }, _reporter, now);

        var row = _db.Incidents.Single(i => i.IncidentId == created.IncidentId);
        Assert.That(row.RespondBy, Is.EqualTo(now.AddHours(4)));
        Assert.That(created.RespondBy, Is.Not.Null);
    }

    [Test]
    public void FR019_OverdueHighIncident_ShowsInListExportAndSendsDeduplicatedNotification()
    {
        var createdAt = DateTime.UtcNow.AddHours(-5);
        var overdue = _incidents.CreateIncident(new CreateIncidentRequest
        {
            IncidentDate = DateTime.UtcNow.AddHours(8).ToString("yyyy-MM-dd"),
            Description = "High severity incident left Open for 5 hours.",
            Type = "Malware",
            Severity = "High"
        }, _reporter, createdAt);

        var fresh = _incidents.CreateIncident(new CreateIncidentRequest
        {
            IncidentDate = DateTime.UtcNow.AddHours(8).ToString("yyyy-MM-dd"),
            Description = "Fresh Low severity incident.",
            Type = "Other",
            Severity = "Low"
        }, _reporter, DateTime.UtcNow);

        // Detail marks overdue accurately
        var overdueDetail = _incidents.GetIncidentById(overdue.IncidentId, _admin);
        Assert.That(overdueDetail.IsOverdue, Is.True);
        Assert.That(overdueDetail.RespondBy, Is.Not.Null);

        var freshDetail = _incidents.GetIncidentById(fresh.IncidentId, _admin);
        Assert.That(freshDetail.IsOverdue, Is.False);

        // List filter overdue=true returns only the overdue incident
        var listResult = _list.GetIncidents(_admin, new IncidentFilterQuery { Overdue = "true" });
        Assert.That(listResult.Total, Is.EqualTo(1));
        Assert.That(listResult.Items[0].IncidentId, Is.EqualTo(overdue.IncidentId));
        Assert.That(listResult.Items[0].IsOverdue, Is.True);
        Assert.That(listResult.Items[0].RespondBy, Is.Not.Null);

        // CSV export overdue=true returns only the overdue incident
        string csv = _export.BuildCsv(_admin, new IncidentFilterQuery { Overdue = "true" });
        string[] lines = csv.Trim().Split("\r\n");
        Assert.That(lines.Length, Is.EqualTo(2));
        Assert.That(lines[1], Does.StartWith($"{overdue.IncidentId},"));

        // Overdue notification created once per recipient despite repeated list/detail reads
        int adminNoteCountFirst = _db.Notifications.Count(n =>
            n.IncidentId == overdue.IncidentId && n.UserId == _admin.UserId);
        Assert.That(adminNoteCountFirst, Is.EqualTo(1));

        _list.GetIncidents(_admin, new IncidentFilterQuery { Overdue = "true" });
        _incidents.GetIncidentById(overdue.IncidentId, _admin);
        _targets.NotifyOverdueIncidents(_notifications, DateTime.UtcNow);

        int adminNoteCountAfter = _db.Notifications.Count(n =>
            n.IncidentId == overdue.IncidentId && n.UserId == _admin.UserId);
        Assert.That(adminNoteCountAfter, Is.EqualTo(1));
    }

    [Test]
    public void FR019_ResponseTargetSettings_AdminCanUpdate_NonAdminForbidden_ValidationEnforced()
    {
        // Reporter cannot read or update
        Assert.That(Assert.Throws<IncidentLifecycleException>(() =>
            _targets.GetTargets(_reporter))!.StatusCode, Is.EqualTo(403));
        Assert.That(Assert.Throws<IncidentLifecycleException>(() =>
            _targets.UpdateTargets(new UpdateResponseTargetsRequest(), _reporter))!.StatusCode, Is.EqualTo(403));

        // IT Staff can read but cannot update
        Assert.That(_targets.GetTargets(_staff).Targets.Count, Is.EqualTo(4));
        Assert.That(Assert.Throws<IncidentLifecycleException>(() =>
            _targets.UpdateTargets(new UpdateResponseTargetsRequest(), _staff))!.StatusCode, Is.EqualTo(403));

        // Negative or zero hours rejected
        var bad = Assert.Throws<IncidentLifecycleException>(() =>
            _targets.UpdateTargets(new UpdateResponseTargetsRequest
            {
                Targets = new List<ResponseTargetUpdateItem>
                {
                    new() { Severity = "Critical", HoursToStart = 0 },
                    new() { Severity = "High", HoursToStart = 2 },
                    new() { Severity = "Medium", HoursToStart = 12 },
                    new() { Severity = "Low", HoursToStart = 48 }
                }
            }, _admin))!;
        Assert.That(bad.StatusCode, Is.EqualTo(400));

        // Admin updates targets
        var updated = _targets.UpdateTargets(new UpdateResponseTargetsRequest
        {
            Targets = new List<ResponseTargetUpdateItem>
            {
                new() { Severity = "Critical", HoursToStart = 1 },
                new() { Severity = "High", HoursToStart = 2 },
                new() { Severity = "Medium", HoursToStart = 12 },
                new() { Severity = "Low", HoursToStart = 48 }
            }
        }, _admin);
        Assert.That(updated.Targets.Single(t => t.Severity == "High").HoursToStart, Is.EqualTo(2));

        // New High incident uses updated 2-hour target
        var now = new DateTime(2026, 12, 24, 5, 0, 0, DateTimeKind.Utc);
        var created = _incidents.CreateIncident(new CreateIncidentRequest
        {
            IncidentDate = "2026-12-24",
            Description = "Testing updated response target.",
            Type = "Other",
            Severity = "High"
        }, _reporter, now);
        var saved = _db.Incidents.Single(i => i.IncidentId == created.IncidentId);
        Assert.That(saved.RespondBy, Is.EqualTo(now.AddHours(2)));
    }
}
