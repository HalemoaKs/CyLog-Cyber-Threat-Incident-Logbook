using CyLog.Data;
using CyLog.Models;
using CyLog.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace CyLog.Tests;

[TestFixture]
public class DashboardTests
{
    private SqliteConnection _connection = null!;
    private AppDbContext _db = null!;
    private DashboardService _service = null!;
    private int _reporterId;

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
        _db.Users.Add(reporter);
        _db.SaveChanges();
        _reporterId = reporter.UserId;

        _service = new DashboardService(_db);
    }

    [TearDown]
    public void TearDown()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private void AddIncident(string type, string severity, string status, string? outcome)
    {
        var incident = new Incident
        {
            Description = "test",
            Type = type,
            Severity = severity,
            Status = status,
            ResolutionOutcome = outcome,
            ReportedBy = _reporterId
        };
        _db.Incidents.Add(incident);
        _db.SaveChanges();
    }

    // 6 incidents: 3 Closed (two False Alarm, one Duplicate), 1 Resolved/Fixed, 1 Open, 1 Investigating
    private void SeedSample()
    {
        AddIncident("Phishing", "High", "Open", null);
        AddIncident("Phishing", "Critical", "Resolved", "Fixed");
        AddIncident("Malware", "Low", "Investigating", null);
        AddIncident("Other", "Medium", "Closed", "False Alarm");
        AddIncident("Other", "Medium", "Closed", "False Alarm");
        AddIncident("Password Compromise", "High", "Closed", "Duplicate");
    }

    private User Staff()
    {
        return new User { UserId = 1, Role = "IT Staff", IsActive = true };
    }

    private User Admin()
    {
        return new User { UserId = 2, Role = "Administrator", IsActive = true };
    }

    // ---------- access ----------

    [Test]
    public void NullUser_Returns401()
    {
        var ex = Assert.Throws<IncidentLifecycleException>(() => _service.GetSummary(null))!;
        Assert.That(ex.StatusCode, Is.EqualTo(401));
        Assert.That(ex.Code, Is.EqualTo("UNAUTHENTICATED"));
    }

    [Test]
    public void Reporter_Returns403()
    {
        var reporter = new User { UserId = _reporterId, Role = "Reporter", IsActive = true };
        var ex = Assert.Throws<IncidentLifecycleException>(() => _service.GetSummary(reporter))!;
        Assert.That(ex.StatusCode, Is.EqualTo(403));
        Assert.That(ex.Code, Is.EqualTo("FORBIDDEN"));
    }

    [Test]
    public void ITStaff_And_Admin_Allowed()
    {
        SeedSample();
        Assert.That(_service.GetSummary(Staff()).Total, Is.EqualTo(6));
        Assert.That(_service.GetSummary(Admin()).Total, Is.EqualTo(6));
    }

    // ---------- counts ----------

    [Test]
    public void ByStatus_CountsEveryStatus()
    {
        SeedSample();
        var result = _service.GetSummary(Staff());

        Assert.That(result.ByStatus["Open"], Is.EqualTo(1));
        Assert.That(result.ByStatus["Investigating"], Is.EqualTo(1));
        Assert.That(result.ByStatus["Resolved"], Is.EqualTo(1));
        Assert.That(result.ByStatus["Closed"], Is.EqualTo(3));
    }

    [Test]
    public void ByType_CountsAndKeepsZeros()
    {
        SeedSample();
        var result = _service.GetSummary(Staff());

        Assert.That(result.ByType["Phishing"], Is.EqualTo(2));
        Assert.That(result.ByType["Malware"], Is.EqualTo(1));
        Assert.That(result.ByType["Other"], Is.EqualTo(2));
        Assert.That(result.ByType["Password Compromise"], Is.EqualTo(1));
        Assert.That(result.ByType["Unauthorized Access"], Is.EqualTo(0));
        Assert.That(result.ByType.Count, Is.EqualTo(7));
    }

    [Test]
    public void BySeverity_Counts()
    {
        SeedSample();
        var result = _service.GetSummary(Staff());

        Assert.That(result.BySeverity["Low"], Is.EqualTo(1));
        Assert.That(result.BySeverity["Medium"], Is.EqualTo(2));
        Assert.That(result.BySeverity["High"], Is.EqualTo(2));
        Assert.That(result.BySeverity["Critical"], Is.EqualTo(1));
    }

    [Test]
    public void ByOutcome_IncludesFalseAlarmAndDuplicate_BR13()
    {
        SeedSample();
        var result = _service.GetSummary(Staff());

        Assert.That(result.ByOutcome["Fixed"], Is.EqualTo(1));
        Assert.That(result.ByOutcome["False Alarm"], Is.EqualTo(2));
        Assert.That(result.ByOutcome["Duplicate"], Is.EqualTo(1));
        Assert.That(result.ByOutcome["Mitigated"], Is.EqualTo(0));
        Assert.That(result.ByOutcome["Escalated"], Is.EqualTo(0));
        Assert.That(result.ByOutcome["Accepted Risk"], Is.EqualTo(0));
    }

    [Test]
    public void ByOutcome_IgnoresIncidentsWithoutOutcome()
    {
        SeedSample();
        var result = _service.GetSummary(Staff());

        // 6 incidents but only 4 have an outcome
        Assert.That(result.ByOutcome.Values.Sum(), Is.EqualTo(4));
    }

    [Test]
    public void StatusTypeAndSeverityTotals_EqualTotal()
    {
        SeedSample();
        var result = _service.GetSummary(Staff());

        Assert.That(result.ByStatus.Values.Sum(), Is.EqualTo(result.Total));
        Assert.That(result.ByType.Values.Sum(), Is.EqualTo(result.Total));
        Assert.That(result.BySeverity.Values.Sum(), Is.EqualTo(result.Total));
    }

    [Test]
    public void NoIncidents_ReturnsAllZeros()
    {
        var result = _service.GetSummary(Admin());

        Assert.That(result.Total, Is.EqualTo(0));
        Assert.That(result.ByStatus.Count, Is.EqualTo(4));
        Assert.That(result.ByStatus.Values.Sum(), Is.EqualTo(0));
        Assert.That(result.ByOutcome.Count, Is.EqualTo(6));
        Assert.That(result.ByOutcome.Values.Sum(), Is.EqualTo(0));
    }
}
