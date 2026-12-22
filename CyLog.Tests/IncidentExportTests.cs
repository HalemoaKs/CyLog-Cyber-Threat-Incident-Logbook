using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NUnit.Framework;

namespace CyLog.Tests;

[TestFixture]
public class IncidentExportTests
{
    private const string Header =
        "incident_id,incident_date,type,severity,status,resolution_outcome,phishing_label,assigned_to,reported_by,resolution_summary";

    private SqliteConnection _connection = null!;
    private AppDbContext _db = null!;
    private IncidentListService _list = null!;
    private IncidentExportService _service = null!;

    private int _reporter1;
    private int _staff;
    private int _admin;

    private int _a; // Phishing, High, Open, Mark Cruz, unassigned
    private int _b; // Malware, Low, Investigating, Mark Cruz, Ana Reyes
    private int _c; // Phishing, Critical, Resolved/Fixed, Joy Lim, Ana Reyes, summary with a comma, Possible Phishing
    private int _d; // Other, Medium, Closed/False Alarm, Joy Lim, Ana Reyes, summary starting with =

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
        _staff = st.UserId;
        _admin = ad.UserId;

        var a = new Incident { Description = "a", Type = "Phishing", Severity = "High", Status = "Open", ReportedBy = r1.UserId, IncidentDate = new DateTime(2026, 10, 20) };
        var b = new Incident { Description = "b", Type = "Malware", Severity = "Low", Status = "Investigating", ReportedBy = r1.UserId, AssignedTo = st.UserId, IncidentDate = new DateTime(2026, 10, 22) };
        var c = new Incident { Description = "c", Type = "Phishing", Severity = "Critical", Status = "Resolved", ReportedBy = r2.UserId, AssignedTo = st.UserId, ResolutionOutcome = "Fixed", ResolutionSummary = "Blocked sender, reset password", PhishingLabel = "Possible Phishing", IncidentDate = new DateTime(2026, 10, 23) };
        var d = new Incident { Description = "d", Type = "Other", Severity = "Medium", Status = "Closed", ReportedBy = r2.UserId, AssignedTo = st.UserId, ResolutionOutcome = "False Alarm", ResolutionSummary = "=HYPERLINK(\"http://x\")", IncidentDate = new DateTime(2026, 10, 24) };
        _db.Incidents.AddRange(a, b, c, d);
        _db.SaveChanges();
        _a = a.IncidentId;
        _b = b.IncidentId;
        _c = c.IncidentId;
        _d = d.IncidentId;

        _list = new IncidentListService(_db);
        _service = new IncidentExportService(_db, _list);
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

    private static List<string> Lines(string csv)
    {
        return csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    // ids from the first column, header skipped
    private static List<int> CsvIds(string csv)
    {
        var ids = new List<int>();
        var lines = Lines(csv);
        for (int i = 1; i < lines.Count; i++)
        {
            ids.Add(int.Parse(lines[i].Split(',')[0]));
        }
        return ids;
    }

    // ---------- access ----------

    [Test]
    public void NullUser_Returns401()
    {
        var ex = Assert.Throws<IncidentLifecycleException>(() => _service.BuildCsv(null, new IncidentFilterQuery()))!;
        Assert.That(ex.StatusCode, Is.EqualTo(401));
    }

    [Test]
    public void Reporter_Returns403()
    {
        var reporter = new User { UserId = _reporter1, Role = "Reporter", IsActive = true };
        var ex = Assert.Throws<IncidentLifecycleException>(() => _service.BuildCsv(reporter, new IncidentFilterQuery()))!;
        Assert.That(ex.StatusCode, Is.EqualTo(403));
        Assert.That(ex.Code, Is.EqualTo("FORBIDDEN"));
    }

    [Test]
    public void ITStaff_And_Admin_CanExport()
    {
        Assert.That(_service.BuildCsv(Staff(), new IncidentFilterQuery()), Does.StartWith(Header));
        Assert.That(_service.BuildCsv(Admin(), new IncidentFilterQuery()), Does.StartWith(Header));
    }

    // ---------- content ----------

    [Test]
    public void Csv_HasHeader_AndOneRowPerIncident()
    {
        var lines = Lines(_service.BuildCsv(Staff(), new IncidentFilterQuery()));

        Assert.That(lines[0], Is.EqualTo(Header));
        Assert.That(lines.Count, Is.EqualTo(5)); // header + 4 incidents
    }

    [Test]
    public void Csv_RowsMatchTheList_SameRowsSameOrder()
    {
        var filter = new IncidentFilterQuery { Type = "Phishing" };

        var listIds = _list.GetIncidents(Staff(), filter).Items.Select(i => i.IncidentId).ToList();
        var csvIds = CsvIds(_service.BuildCsv(Staff(), filter));

        Assert.That(csvIds, Is.EqualTo(listIds));
    }

    [Test]
    public void Csv_RowsMatchTheList_WithNoFilter()
    {
        var listIds = _list.GetIncidents(Staff(), new IncidentFilterQuery()).Items.Select(i => i.IncidentId).ToList();
        var csvIds = CsvIds(_service.BuildCsv(Staff(), new IncidentFilterQuery()));

        Assert.That(csvIds, Is.EqualTo(listIds));
    }

    [Test]
    public void Csv_RespectsFilters()
    {
        var csv = _service.BuildCsv(Staff(), new IncidentFilterQuery { Status = "Open" });

        Assert.That(CsvIds(csv), Is.EqualTo(new List<int> { _a }));
    }

    [Test]
    public void Csv_IgnoresPaging_ExportsEveryRow()
    {
        var csv = _service.BuildCsv(Staff(), new IncidentFilterQuery { Page = "2", PageSize = "1" });

        Assert.That(CsvIds(csv).Count, Is.EqualTo(4));
    }

    [Test]
    public void Csv_ShowsOutcome_Label_AndNames()
    {
        var csv = _service.BuildCsv(Staff(), new IncidentFilterQuery { Type = "Phishing", Status = "Resolved" });
        var lines = Lines(csv);

        Assert.That(lines.Count, Is.EqualTo(2));
        Assert.That(lines[1], Is.EqualTo(_c + ",2026-10-23,Phishing,Critical,Resolved,Fixed,Possible Phishing,Ana Reyes,Joy Lim,\"Blocked sender, reset password\""));
    }

    [Test]
    public void Csv_UnassignedAndNoOutcome_AreBlank_LabelIsNone()
    {
        var csv = _service.BuildCsv(Staff(), new IncidentFilterQuery { Status = "Open" });
        var lines = Lines(csv);

        Assert.That(lines[1], Is.EqualTo(_a + ",2026-10-20,Phishing,High,Open,,None,,Mark Cruz,"));
    }

    // ---------- formula safety and escaping ----------

    [Test]
    public void Csv_FormulaCell_GetsApostrophe()
    {
        var csv = _service.BuildCsv(Staff(), new IncidentFilterQuery { Status = "Closed" });
        var lines = Lines(csv);

        // summary =HYPERLINK("http://x") becomes '=HYPERLINK(""http://x"") inside quotes
        Assert.That(lines[1], Does.EndWith("\"'=HYPERLINK(\"\"http://x\"\")\""));
    }

    [Test]
    public void CsvCell_Rules()
    {
        Assert.That(IncidentExportService.CsvCell(null), Is.EqualTo(""));
        Assert.That(IncidentExportService.CsvCell(""), Is.EqualTo(""));
        Assert.That(IncidentExportService.CsvCell("hello"), Is.EqualTo("hello"));
        Assert.That(IncidentExportService.CsvCell("=1+1"), Is.EqualTo("'=1+1"));
        Assert.That(IncidentExportService.CsvCell("+cmd"), Is.EqualTo("'+cmd"));
        Assert.That(IncidentExportService.CsvCell("-cmd"), Is.EqualTo("'-cmd"));
        Assert.That(IncidentExportService.CsvCell("@sum"), Is.EqualTo("'@sum"));
        Assert.That(IncidentExportService.CsvCell("a,b"), Is.EqualTo("\"a,b\""));
        Assert.That(IncidentExportService.CsvCell("say \"hi\""), Is.EqualTo("\"say \"\"hi\"\"\""));
        Assert.That(IncidentExportService.CsvCell("line1\nline2"), Is.EqualTo("\"line1\nline2\""));
        Assert.That(IncidentExportService.CsvCell("2026-10-23"), Is.EqualTo("2026-10-23"));
    }

    // ---------- empty and invalid ----------

    [Test]
    public void NoMatchingIncidents_Returns404WithMessage()
    {
        var filter = new IncidentFilterQuery { Type = "Malware", Status = "Closed" };
        var ex = Assert.Throws<IncidentLifecycleException>(() => _service.BuildCsv(Staff(), filter))!;

        Assert.That(ex.StatusCode, Is.EqualTo(404));
        Assert.That(ex.Code, Is.EqualTo("NOT_FOUND"));
        Assert.That(ex.Message, Is.EqualTo("No incidents match your filters."));
    }

    [Test]
    public void BadFilter_Returns400WithField()
    {
        var ex = Assert.Throws<IncidentLifecycleException>(() => _service.BuildCsv(Staff(), new IncidentFilterQuery { Type = "Spam" }))!;

        Assert.That(ex.StatusCode, Is.EqualTo(400));
        Assert.That(ex.Field, Is.EqualTo("type"));
    }
}
