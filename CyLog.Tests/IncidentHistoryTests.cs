using CyLog.Data;
using CyLog.Models;
using CyLog.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace CyLog.Tests;

[TestFixture]
public class IncidentHistoryTests
{
    private SqliteConnection _connection = null!;
    private AppDbContext _db = null!;
    private IncidentHistoryService _service = null!;
    private int _incidentId;
    private int _adminId;
    private int _staffId;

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
        var admin = new User { FullName = "Lea Santos", Email = "lea@school.edu", Role = "Administrator", IsActive = true };
        _db.Users.AddRange(reporter, staff, admin);
        _db.SaveChanges();

        var incident = new Incident
        {
            IncidentDate = DateTime.UtcNow,
            Description = "Suspicious payroll email",
            Type = "Phishing",
            Severity = "Medium",
            Status = "Open",
            ReportedBy = reporter.UserId
        };
        _db.Incidents.Add(incident);
        _db.SaveChanges();

        _incidentId = incident.IncidentId;
        _staffId = staff.UserId;
        _adminId = admin.UserId;
        _service = new IncidentHistoryService(_db);
    }

    [TearDown]
    public void TearDown()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private User MakeUser(int id, string role)
    {
        return new User { UserId = id, Role = role, IsActive = true };
    }

    [Test]
    public void RecordHistory_SavesWhoWhatWhen()
    {
        _service.RecordHistory(_incidentId, _staffId, "status", "Open", "Investigating");
        _db.SaveChanges();

        var row = _db.IncidentHistories.Single();
        Assert.That(row.IncidentId, Is.EqualTo(_incidentId));
        Assert.That(row.ChangedBy, Is.EqualTo(_staffId));
        Assert.That(row.FieldChanged, Is.EqualTo("status"));
        Assert.That(row.OldValue, Is.EqualTo("Open"));
        Assert.That(row.NewValue, Is.EqualTo("Investigating"));
        Assert.That(row.ChangedAt, Is.Not.EqualTo(default(DateTime)));
    }

    [Test]
    public void RecordHistory_SameOldAndNew_IsSkipped()
    {
        _service.RecordHistory(_incidentId, _staffId, "status", "Open", "Open");
        _db.SaveChanges();

        Assert.That(_db.IncidentHistories.Count(), Is.EqualTo(0));
    }

    [Test]
    public void RecordHistory_ChangedByZero_IsStoredAsSystem()
    {
        _service.RecordHistory(_incidentId, 0, "status", "Resolved", "Investigating");
        _db.SaveChanges();

        Assert.That(_db.IncidentHistories.Single().ChangedBy, Is.Null);
    }

    [Test]
    public void RecordHistory_EmptyField_Throws400()
    {
        var ex = Assert.Throws<IncidentLifecycleException>(() =>
            _service.RecordHistory(_incidentId, _staffId, "", "a", "b"))!;
        Assert.That(ex.StatusCode, Is.EqualTo(400));
    }

    [Test]
    public void GetHistory_NullUser_Returns401()
    {
        var ex = Assert.Throws<IncidentLifecycleException>(() => _service.GetHistory(null, _incidentId))!;
        Assert.That(ex.StatusCode, Is.EqualTo(401));
        Assert.That(ex.Code, Is.EqualTo("UNAUTHENTICATED"));
    }

    [Test]
    public void GetHistory_Reporter_Returns403()
    {
        var ex = Assert.Throws<IncidentLifecycleException>(() =>
            _service.GetHistory(MakeUser(99, "Reporter"), _incidentId))!;
        Assert.That(ex.StatusCode, Is.EqualTo(403));
        Assert.That(ex.Code, Is.EqualTo("FORBIDDEN"));
    }

    [Test]
    public void GetHistory_UnknownIncident_Returns404()
    {
        var ex = Assert.Throws<IncidentLifecycleException>(() =>
            _service.GetHistory(MakeUser(_staffId, "IT Staff"), 9999))!;
        Assert.That(ex.StatusCode, Is.EqualTo(404));
        Assert.That(ex.Code, Is.EqualTo("NOT_FOUND"));
    }

    [Test]
    public void GetHistory_ITStaff_ReturnsOldestFirst()
    {
        _service.RecordHistory(_incidentId, _staffId, "assigned_to", null, _staffId.ToString());
        _service.RecordHistory(_incidentId, _staffId, "status", "Open", "Investigating");
        _db.SaveChanges();

        var result = _service.GetHistory(MakeUser(_staffId, "IT Staff"), _incidentId);

        Assert.That(result.Items.Count, Is.EqualTo(2));
        Assert.That(result.Items[0].FieldChanged, Is.EqualTo("assigned_to"));
        Assert.That(result.Items[1].FieldChanged, Is.EqualTo("status"));
        Assert.That(result.Items[1].ChangedBy, Is.EqualTo(_staffId));
        Assert.That(result.Items[1].ChangedAt, Does.EndWith("+08:00"));
    }

    [Test]
    public void GetHistory_Administrator_Allowed()
    {
        _service.RecordHistory(_incidentId, _adminId, "status", "Resolved", "Closed");
        _db.SaveChanges();

        var result = _service.GetHistory(MakeUser(_adminId, "Administrator"), _incidentId);

        Assert.That(result.Items.Count, Is.EqualTo(1));
    }

    [Test]
    public void GetHistory_OnlyReturnsRowsOfThatIncident()
    {
        var other = new Incident
        {
            IncidentDate = DateTime.UtcNow,
            Description = "Other",
            Type = "Malware",
            Severity = "Low",
            Status = "Open",
            ReportedBy = _staffId
        };
        _db.Incidents.Add(other);
        _db.SaveChanges();

        _service.RecordHistory(_incidentId, _staffId, "status", "Open", "Investigating");
        _service.RecordHistory(other.IncidentId, _staffId, "status", "Open", "Investigating");
        _db.SaveChanges();

        var result = _service.GetHistory(MakeUser(_staffId, "IT Staff"), _incidentId);

        Assert.That(result.Items.Count, Is.EqualTo(1));
    }

    [Test]
    public void HistoryEntry_CannotBeEdited()
    {
        _service.RecordHistoryAndSave(_incidentId, _staffId, "status", "Open", "Investigating");

        var row = _db.IncidentHistories.First();
        row.NewValue = "Closed";

        Assert.Throws<InvalidOperationException>(() => _db.SaveChanges());
    }

    [Test]
    public void HistoryEntry_CannotBeDeleted()
    {
        _service.RecordHistoryAndSave(_incidentId, _staffId, "status", "Open", "Investigating");

        var row = _db.IncidentHistories.First();
        _db.IncidentHistories.Remove(row);

        Assert.Throws<InvalidOperationException>(() => _db.SaveChanges());
    }
}
