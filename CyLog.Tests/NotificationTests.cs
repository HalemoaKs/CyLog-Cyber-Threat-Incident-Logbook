using CyLog.Data;
using CyLog.Models;
using CyLog.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace CyLog.Tests;

[TestFixture]
public class NotificationTests
{
    private SqliteConnection _connection = null!;
    private AppDbContext _db = null!;
    private NotificationService _service = null!;

    private int _reporter;
    private int _staff;
    private int _admin1;
    private int _admin2;
    private int _adminInactive;
    private int _incidentId;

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

        var reporter = new User { FullName = "Mark Cruz", Email = "mark@school.edu", Role = "Reporter", IsActive = true };
        var staff = new User { FullName = "Ana Reyes", Email = "ana@school.edu", Role = "IT Staff", IsActive = true };
        var admin1 = new User { FullName = "Lea Santos", Email = "lea@school.edu", Role = "Administrator", IsActive = true };
        var admin2 = new User { FullName = "Ben Tan", Email = "ben@school.edu", Role = "Administrator", IsActive = true };
        var adminOff = new User { FullName = "Old Admin", Email = "old@school.edu", Role = "Administrator", IsActive = false };
        _db.Users.AddRange(reporter, staff, admin1, admin2, adminOff);
        _db.SaveChanges();
        _reporter = reporter.UserId;
        _staff = staff.UserId;
        _admin1 = admin1.UserId;
        _admin2 = admin2.UserId;
        _adminInactive = adminOff.UserId;

        var incident = new Incident { Description = "test", Type = "Phishing", Severity = "Medium", Status = "Open", ReportedBy = reporter.UserId };
        _db.Incidents.Add(incident);
        _db.SaveChanges();
        _incidentId = incident.IncidentId;

        // no Smtp settings: only in-app notifications
        _service = MakeService(new Dictionary<string, string?>());
    }

    [TearDown]
    public void TearDown()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private NotificationService MakeService(Dictionary<string, string?> settings)
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new NotificationService(_db, config, NullLogger<NotificationService>.Instance);
    }

    private User Me(int id, string role)
    {
        return new User { UserId = id, Role = role, IsActive = true };
    }

    // ---------- creating notifications ----------

    [Test]
    public void NotifyUserAndSave_CreatesUnreadNotification()
    {
        _service.NotifyUserAndSave(_staff, _incidentId, "Incident assigned to you.");

        var note = _db.Notifications.Single();
        Assert.That(note.UserId, Is.EqualTo(_staff));
        Assert.That(note.IncidentId, Is.EqualTo(_incidentId));
        Assert.That(note.Message, Is.EqualTo("Incident assigned to you."));
        Assert.That(note.IsRead, Is.False);
        Assert.That(note.CreatedAt, Is.Not.EqualTo(default(DateTime)));
    }

    [Test]
    public void NotifyUser_DoesNotSave_CallerSaveKeepsIt()
    {
        _service.NotifyUser(_staff, _incidentId, "Assigned.");
        _db.SaveChanges();

        Assert.That(_db.Notifications.Count(), Is.EqualTo(1));
    }

    [Test]
    public void NotifyUser_UnknownUserOrZero_IsSkipped()
    {
        _service.NotifyUserAndSave(9999, _incidentId, "Hello");
        _service.NotifyUserAndSave(0, _incidentId, "Hello");

        Assert.That(_db.Notifications.Count(), Is.EqualTo(0));
    }

    [Test]
    public void NotifyUser_EmptyMessage_Throws400()
    {
        var ex = Assert.Throws<IncidentLifecycleException>(() => _service.NotifyUser(_staff, _incidentId, " "))!;
        Assert.That(ex.StatusCode, Is.EqualTo(400));
        Assert.That(ex.Field, Is.EqualTo("message"));
    }

    [Test]
    public void NotifyAdministrators_OnlyActiveAdministrators()
    {
        _service.NotifyAdministrators(_incidentId, "Waiting for closure review.");
        _db.SaveChanges();

        var recipients = _db.Notifications.Select(n => n.UserId).ToList();
        Assert.That(recipients, Is.EquivalentTo(new List<int> { _admin1, _admin2 }));
        Assert.That(recipients, Does.Not.Contain(_adminInactive));
    }

    [Test]
    public void EmailFailure_StillCreatesInAppNotification()
    {
        // nothing listens on 127.0.0.1:1, so the email fails right away
        var service = MakeService(new Dictionary<string, string?>
        {
            { "Smtp:Host", "127.0.0.1" },
            { "Smtp:Port", "1" },
            { "Smtp:From", "cylog@school.edu" }
        });

        Assert.DoesNotThrow(() => service.NotifyUserAndSave(_staff, _incidentId, "Assigned."));
        Assert.That(_db.Notifications.Count(), Is.EqualTo(1));
    }

    // ---------- listing ----------

    [Test]
    public void GetNotifications_NullUser_Returns401()
    {
        var ex = Assert.Throws<IncidentLifecycleException>(() => _service.GetNotifications(null, null, null, null))!;
        Assert.That(ex.StatusCode, Is.EqualTo(401));
        Assert.That(ex.Code, Is.EqualTo("UNAUTHENTICATED"));
    }

    [Test]
    public void GetNotifications_OnlyOwn_NewestFirst_AnyRole()
    {
        _service.NotifyUserAndSave(_staff, _incidentId, "first");
        _service.NotifyUserAndSave(_staff, _incidentId, "second");
        _service.NotifyUserAndSave(_reporter, _incidentId, "for reporter");

        var staffList = _service.GetNotifications(Me(_staff, "IT Staff"), null, null, null);
        Assert.That(staffList.Total, Is.EqualTo(2));
        Assert.That(staffList.Items[0].Message, Is.EqualTo("second"));
        Assert.That(staffList.Items[1].Message, Is.EqualTo("first"));
        Assert.That(staffList.Items[0].CreatedAt, Does.EndWith("+08:00"));

        var reporterList = _service.GetNotifications(Me(_reporter, "Reporter"), null, null, null);
        Assert.That(reporterList.Total, Is.EqualTo(1));
        Assert.That(reporterList.Items[0].Message, Is.EqualTo("for reporter"));
    }

    [Test]
    public void GetNotifications_UnreadFilter_And_UnreadCount()
    {
        _service.NotifyUserAndSave(_staff, _incidentId, "one");
        _service.NotifyUserAndSave(_staff, _incidentId, "two");
        int firstId = _db.Notifications.OrderBy(n => n.NotificationId).First().NotificationId;
        _service.MarkRead(Me(_staff, "IT Staff"), firstId);

        var unread = _service.GetNotifications(Me(_staff, "IT Staff"), "true", null, null);
        Assert.That(unread.Total, Is.EqualTo(1));
        Assert.That(unread.Items[0].Message, Is.EqualTo("two"));
        Assert.That(unread.UnreadCount, Is.EqualTo(1));

        var all = _service.GetNotifications(Me(_staff, "IT Staff"), "false", null, null);
        Assert.That(all.Total, Is.EqualTo(2));
        Assert.That(all.UnreadCount, Is.EqualTo(1));
    }

    [Test]
    public void GetNotifications_Paging()
    {
        _service.NotifyUserAndSave(_staff, _incidentId, "n1");
        _service.NotifyUserAndSave(_staff, _incidentId, "n2");
        _service.NotifyUserAndSave(_staff, _incidentId, "n3");

        var result = _service.GetNotifications(Me(_staff, "IT Staff"), null, "2", "2");

        Assert.That(result.Page, Is.EqualTo(2));
        Assert.That(result.PageSize, Is.EqualTo(2));
        Assert.That(result.Total, Is.EqualTo(3));
        Assert.That(result.Items.Count, Is.EqualTo(1));
        Assert.That(result.Items[0].Message, Is.EqualTo("n1"));
    }

    [Test]
    public void GetNotifications_BadValues_Return400()
    {
        var ex1 = Assert.Throws<IncidentLifecycleException>(() => _service.GetNotifications(Me(_staff, "IT Staff"), "maybe", null, null))!;
        Assert.That(ex1.Field, Is.EqualTo("unread"));

        var ex2 = Assert.Throws<IncidentLifecycleException>(() => _service.GetNotifications(Me(_staff, "IT Staff"), null, "0", null))!;
        Assert.That(ex2.Field, Is.EqualTo("page"));

        var ex3 = Assert.Throws<IncidentLifecycleException>(() => _service.GetNotifications(Me(_staff, "IT Staff"), null, null, "x"))!;
        Assert.That(ex3.Field, Is.EqualTo("page_size"));
        Assert.That(ex3.StatusCode, Is.EqualTo(400));
    }

    // ---------- mark as read ----------

    [Test]
    public void MarkRead_SetsIsRead_AndIsRepeatable()
    {
        _service.NotifyUserAndSave(_staff, _incidentId, "one");
        int id = _db.Notifications.Single().NotificationId;

        var first = _service.MarkRead(Me(_staff, "IT Staff"), id);
        var second = _service.MarkRead(Me(_staff, "IT Staff"), id);

        Assert.That(first.IsRead, Is.True);
        Assert.That(second.IsRead, Is.True);
        Assert.That(_db.Notifications.Single().IsRead, Is.True);
    }

    [Test]
    public void MarkRead_NullUser_Returns401()
    {
        var ex = Assert.Throws<IncidentLifecycleException>(() => _service.MarkRead(null, 1))!;
        Assert.That(ex.StatusCode, Is.EqualTo(401));
    }

    [Test]
    public void MarkRead_UnknownId_Returns404()
    {
        var ex = Assert.Throws<IncidentLifecycleException>(() => _service.MarkRead(Me(_staff, "IT Staff"), 9999))!;
        Assert.That(ex.StatusCode, Is.EqualTo(404));
        Assert.That(ex.Code, Is.EqualTo("NOT_FOUND"));
    }

    [Test]
    public void MarkRead_SomeoneElsesNotification_Returns403_AndStaysUnread()
    {
        _service.NotifyUserAndSave(_staff, _incidentId, "for staff");
        int id = _db.Notifications.Single().NotificationId;

        var ex = Assert.Throws<IncidentLifecycleException>(() => _service.MarkRead(Me(_reporter, "Reporter"), id))!;

        Assert.That(ex.StatusCode, Is.EqualTo(403));
        Assert.That(ex.Code, Is.EqualTo("FORBIDDEN"));
        Assert.That(_db.Notifications.Single().IsRead, Is.False);
    }
}
