using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace CyLog.Tests;

[TestFixture]
public class IncidentListTests
{
    private SqliteConnection _connection = null!;
    private AppDbContext _db = null!;
    private IncidentListService _service = null!;

    private int _reporter1;
    private int _reporter2;
    private int _staff;
    private int _admin;

    // incident ids, in creation order
    private int _i1; // Phishing, High, Open, reporter1, 10-20, unassigned
    private int _i2; // Malware, Low, Investigating, reporter1, 10-22, staff
    private int _i3; // Phishing, Critical, Resolved/Fixed, reporter2, 10-23, staff
    private int _i4; // Data Loss or Leak, Medium, Closed/False Alarm, reporter2, 10-24, staff
    private int _i5; // Other, Critical, Open, reporter1, 10-25, overdue, Possible Phishing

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

        var r1 = new User { FullName = "Mark Cruz", Email = "mark@school.edu", Role = "Reporter", IsActive = true };
        var r2 = new User { FullName = "Joy Lim", Email = "joy@school.edu", Role = "Reporter", IsActive = true };
        var st = new User { FullName = "Ana Reyes", Email = "ana@school.edu", Role = "IT Staff", IsActive = true };
        var ad = new User { FullName = "Lea Santos", Email = "lea@school.edu", Role = "Administrator", IsActive = true };
        _db.Users.AddRange(r1, r2, st, ad);
        _db.SaveChanges();
        _reporter1 = r1.UserId;
        _reporter2 = r2.UserId;
        _staff = st.UserId;
        _admin = ad.UserId;

        var a = new Incident { Description = "a", Type = "Phishing", Severity = "High", Status = "Open", ReportedBy = _reporter1, IncidentDate = new DateTime(2026, 10, 20) };
        var b = new Incident { Description = "b", Type = "Malware", Severity = "Low", Status = "Investigating", ReportedBy = _reporter1, AssignedTo = _staff, IncidentDate = new DateTime(2026, 10, 22) };
        var c = new Incident { Description = "c", Type = "Phishing", Severity = "Critical", Status = "Resolved", ReportedBy = _reporter2, AssignedTo = _staff, ResolutionOutcome = "Fixed", IncidentDate = new DateTime(2026, 10, 23) };
        var d = new Incident { Description = "d", Type = "Data Loss or Leak", Severity = "Medium", Status = "Closed", ReportedBy = _reporter2, AssignedTo = _staff, ResolutionOutcome = "False Alarm", IncidentDate = new DateTime(2026, 10, 24) };
        var e = new Incident { Description = "e", Type = "Other", Severity = "Critical", Status = "Open", ReportedBy = _reporter1, PhishingLabel = "Possible Phishing", RespondBy = DateTime.UtcNow.AddHours(-2), IncidentDate = new DateTime(2026, 10, 25) };
        _db.Incidents.AddRange(a, b, c, d, e);
        _db.SaveChanges();
        _i1 = a.IncidentId;
        _i2 = b.IncidentId;
        _i3 = c.IncidentId;
        _i4 = d.IncidentId;
        _i5 = e.IncidentId;

        _service = new IncidentListService(_db);
    }

    [TearDown]
    public void TearDown()
    {
        _db.Dispose();
        _connection.Dispose();
    }

    private User Staff()
    {
        return new User { UserId = _staff, Role = "IT Staff", IsActive = true };
    }

    private User Admin()
    {
        return new User { UserId = _admin, Role = "Administrator", IsActive = true };
    }

    private User Reporter(int id)
    {
        return new User { UserId = id, Role = "Reporter", IsActive = true };
    }

    private static List<int> Ids(FilteredIncidentListResponse response)
    {
        return response.Items.Select(i => i.IncidentId).ToList();
    }

    // ---------- access ----------

    [Test]
    public void NullUser_Returns401()
    {
        var ex = Assert.Throws<IncidentLifecycleException>(() => _service.GetIncidents(null, new IncidentFilterQuery()))!;
        Assert.That(ex.StatusCode, Is.EqualTo(401));
        Assert.That(ex.Code, Is.EqualTo("UNAUTHENTICATED"));
    }

    [Test]
    public void UnknownRole_Returns403()
    {
        var user = new User { UserId = 1, Role = "Guest", IsActive = true };
        var ex = Assert.Throws<IncidentLifecycleException>(() => _service.GetIncidents(user, new IncidentFilterQuery()))!;
        Assert.That(ex.StatusCode, Is.EqualTo(403));
    }

    [Test]
    public void Reporter_SeesOnlyOwnIncidents()
    {
        var result = _service.GetIncidents(Reporter(_reporter1), new IncidentFilterQuery());

        Assert.That(result.Total, Is.EqualTo(3));
        Assert.That(Ids(result), Is.EquivalentTo(new List<int> { _i1, _i2, _i5 }));
    }

    [Test]
    public void Reporter_FilterStillLimitedToOwn()
    {
        var filter = new IncidentFilterQuery { Type = "Phishing" };
        var result = _service.GetIncidents(Reporter(_reporter1), filter);

        Assert.That(Ids(result), Is.EquivalentTo(new List<int> { _i1 }));
    }

    [Test]
    public void ITStaff_And_Admin_SeeAll()
    {
        Assert.That(_service.GetIncidents(Staff(), new IncidentFilterQuery()).Total, Is.EqualTo(5));
        Assert.That(_service.GetIncidents(Admin(), new IncidentFilterQuery()).Total, Is.EqualTo(5));
    }

    // ---------- filters ----------

    [Test]
    public void Filter_ByType()
    {
        var result = _service.GetIncidents(Staff(), new IncidentFilterQuery { Type = "Phishing" });
        Assert.That(Ids(result), Is.EquivalentTo(new List<int> { _i1, _i3 }));
    }

    [Test]
    public void Filter_ByType_IgnoresCase()
    {
        var result = _service.GetIncidents(Staff(), new IncidentFilterQuery { Type = "phishing" });
        Assert.That(result.Total, Is.EqualTo(2));
    }

    [Test]
    public void Filter_ByStatus()
    {
        var result = _service.GetIncidents(Staff(), new IncidentFilterQuery { Status = "Open" });
        Assert.That(Ids(result), Is.EquivalentTo(new List<int> { _i1, _i5 }));
    }

    [Test]
    public void Filter_BySeverity()
    {
        var result = _service.GetIncidents(Staff(), new IncidentFilterQuery { Severity = "High" });
        Assert.That(Ids(result), Is.EquivalentTo(new List<int> { _i1 }));
    }

    [Test]
    public void Filter_ByAssignedTo()
    {
        var result = _service.GetIncidents(Staff(), new IncidentFilterQuery { AssignedTo = _staff.ToString() });
        Assert.That(Ids(result), Is.EquivalentTo(new List<int> { _i2, _i3, _i4 }));
    }

    [Test]
    public void Filter_ByDateRange_IsInclusive()
    {
        var filter = new IncidentFilterQuery { DateFrom = "2026-10-22", DateTo = "2026-10-24" };
        var result = _service.GetIncidents(Staff(), filter);

        Assert.That(Ids(result), Is.EquivalentTo(new List<int> { _i2, _i3, _i4 }));
    }

    [Test]
    public void Filter_ByDateFromOnly()
    {
        var result = _service.GetIncidents(Staff(), new IncidentFilterQuery { DateFrom = "2026-10-24" });
        Assert.That(Ids(result), Is.EquivalentTo(new List<int> { _i4, _i5 }));
    }

    [Test]
    public void Filter_ByPhishingLabel()
    {
        var yes = _service.GetIncidents(Staff(), new IncidentFilterQuery { PhishingLabel = "Possible Phishing" });
        Assert.That(Ids(yes), Is.EquivalentTo(new List<int> { _i5 }));

        var none = _service.GetIncidents(Staff(), new IncidentFilterQuery { PhishingLabel = "None" });
        Assert.That(none.Total, Is.EqualTo(4));
    }

    [Test]
    public void Filter_Overdue_True_And_False()
    {
        var late = _service.GetIncidents(Staff(), new IncidentFilterQuery { Overdue = "true" });
        Assert.That(Ids(late), Is.EquivalentTo(new List<int> { _i5 }));
        Assert.That(late.Items[0].IsOverdue, Is.True);

        var notLate = _service.GetIncidents(Staff(), new IncidentFilterQuery { Overdue = "false" });
        Assert.That(notLate.Total, Is.EqualTo(4));
    }

    [Test]
    public void Filter_ByResolutionOutcome()
    {
        var result = _service.GetIncidents(Staff(), new IncidentFilterQuery { ResolutionOutcome = "False Alarm" });
        Assert.That(Ids(result), Is.EquivalentTo(new List<int> { _i4 }));
    }

    [Test]
    public void Filter_Combined()
    {
        var filter = new IncidentFilterQuery { Type = "Phishing", Status = "Resolved" };
        var result = _service.GetIncidents(Staff(), filter);

        Assert.That(Ids(result), Is.EquivalentTo(new List<int> { _i3 }));
    }

    [Test]
    public void Filter_NoMatch_ReturnsEmptyListNotError()
    {
        var filter = new IncidentFilterQuery { Type = "Malware", Status = "Closed" };
        var result = _service.GetIncidents(Staff(), filter);

        Assert.That(result.Total, Is.EqualTo(0));
        Assert.That(result.Items, Is.Empty);
    }

    // ---------- sorting ----------

    [Test]
    public void DefaultSort_ForStaff_CriticalAndHighFirst()
    {
        var result = _service.GetIncidents(Staff(), new IncidentFilterQuery());

        // Critical (newest first), High, Medium, Low
        Assert.That(Ids(result), Is.EqualTo(new List<int> { _i5, _i3, _i1, _i4, _i2 }));
    }

    [Test]
    public void ExplicitSort_Newest_ForStaff()
    {
        var result = _service.GetIncidents(Staff(), new IncidentFilterQuery { Sort = "newest" });

        Assert.That(Ids(result), Is.EqualTo(new List<int> { _i5, _i4, _i3, _i2, _i1 }));
    }

    [Test]
    public void DefaultSort_ForReporter_IsNewestFirst()
    {
        var result = _service.GetIncidents(Reporter(_reporter1), new IncidentFilterQuery());

        Assert.That(Ids(result), Is.EqualTo(new List<int> { _i5, _i2, _i1 }));
    }

    // ---------- paging ----------

    [Test]
    public void Paging_SecondPage()
    {
        var filter = new IncidentFilterQuery { PageSize = "2", Page = "2" };
        var result = _service.GetIncidents(Staff(), filter);

        Assert.That(result.Page, Is.EqualTo(2));
        Assert.That(result.PageSize, Is.EqualTo(2));
        Assert.That(result.Total, Is.EqualTo(5));
        Assert.That(Ids(result), Is.EqualTo(new List<int> { _i1, _i4 }));
    }

    [Test]
    public void Paging_Defaults_And_MaxPageSize()
    {
        var normal = _service.GetIncidents(Staff(), new IncidentFilterQuery());
        Assert.That(normal.Page, Is.EqualTo(1));
        Assert.That(normal.PageSize, Is.EqualTo(20));

        var big = _service.GetIncidents(Staff(), new IncidentFilterQuery { PageSize = "500" });
        Assert.That(big.PageSize, Is.EqualTo(100));
    }

    // ---------- validation ----------

    private void AssertBad(IncidentFilterQuery filter, string field)
    {
        var ex = Assert.Throws<IncidentLifecycleException>(() => _service.GetIncidents(Staff(), filter))!;
        Assert.That(ex.StatusCode, Is.EqualTo(400));
        Assert.That(ex.Code, Is.EqualTo("VALIDATION_ERROR"));
        Assert.That(ex.Field, Is.EqualTo(field));
    }

    [Test]
    public void BadValues_Return400WithField()
    {
        AssertBad(new IncidentFilterQuery { Type = "Spam" }, "type");
        AssertBad(new IncidentFilterQuery { Status = "Done" }, "status");
        AssertBad(new IncidentFilterQuery { Severity = "Urgent" }, "severity");
        AssertBad(new IncidentFilterQuery { AssignedTo = "abc" }, "assigned_to");
        AssertBad(new IncidentFilterQuery { DateFrom = "10/01/2026" }, "date_from");
        AssertBad(new IncidentFilterQuery { DateTo = "not a date" }, "date_to");
        AssertBad(new IncidentFilterQuery { DateFrom = "2026-10-30", DateTo = "2026-10-01" }, "date_from");
        AssertBad(new IncidentFilterQuery { Overdue = "maybe" }, "overdue");
        AssertBad(new IncidentFilterQuery { PhishingLabel = "Scam" }, "phishing_label");
        AssertBad(new IncidentFilterQuery { ResolutionOutcome = "Gone" }, "resolution_outcome");
        AssertBad(new IncidentFilterQuery { Sort = "random" }, "sort");
        AssertBad(new IncidentFilterQuery { Page = "0" }, "page");
        AssertBad(new IncidentFilterQuery { PageSize = "x" }, "page_size");
    }
}
