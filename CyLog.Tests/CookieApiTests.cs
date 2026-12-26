using Microsoft.Extensions.Logging;
using System.Net;
using System.Net.Http.Json;
using CyLog.Data;
using CyLog.Models;
using CyLog.Models.DTOs;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace CyLog.Tests;

[NonParallelizable]
public class CookieApiTests
{
    private WebApplication _app = null!;
    private DirectoryInfo _directory = null!;
    private HttpClient _reporter = null!;
    private HttpClient _staff = null!;
    private int _notificationId;
    private int _reporterId;

    private readonly DenialLog _log = new();

    private sealed class DenialLog : ILoggerProvider, ILogger
    {
        public readonly System.Collections.Concurrent.ConcurrentQueue<string> Entries = new();
        public ILogger CreateLogger(string categoryName) => this;
        public void Dispose() { }
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel level) => level == LogLevel.Warning;
        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? ex,
            Func<TState, Exception?, string> formatter)
        {
            if (id.Name == "AccessDenied") Entries.Enqueue(formatter(state, ex));
        }
    }

    [Test]
    public async Task RestrictedPagesAndClosureLogDenialsWithoutRequestContent()
    {
        _log.Entries.Clear();
        using var page = await _reporter.GetAsync("/users?private=hidden-token");
        Assert.That(page.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        using var closure = await _staff.PostAsJsonAsync("/api/incidents/1/closure-review",
            new { decision = "approve", closure_note = "hidden-token" });
        Assert.That(closure.StatusCode, Is.EqualTo(HttpStatusCode.Forbidden));
        var events = _log.Entries.ToArray();
        Assert.That(events, Has.Length.EqualTo(2));
        Assert.That(events[0], Does.Contain($"user {_reporterId} on GET users"));
        Assert.That(events[1], Does.Contain("closure-review").And.Contain("resource 1"));
        Assert.That(string.Join(" ", events), Does.Not.Contain("hidden-token"));
    }

    [OneTimeSetUp]
    public async Task Start()
    {
        _directory = Directory.CreateTempSubdirectory("cylog-tests-");
        var file = Path.Combine(_directory.FullName, "test.db");
        _app = Program.BuildApp(["--environment=Testing", "--urls=http://127.0.0.1:0",
            $"--ConnectionStrings:DefaultConnection=Data Source={file};Pooling=False",
            "--Logging:LogLevel:Default=Warning", "--Smtp:Host="]);
        _app.Services.GetRequiredService<ILoggerFactory>().AddProvider(_log);
        await _app.StartAsync();
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        _reporterId = db.Users.Single(u => u.Role == "Reporter").UserId;
        var staff = db.Users.First(u => u.Role == "IT Staff" && u.IsActive);
        var note = new Notification { UserId = staff.UserId, IncidentId = 1, Message = "Private" };
        db.Notifications.Add(note);
        db.Incidents.Add(new Incident { ReportedBy = staff.UserId, Description = "Private", Severity = "Low", Type = "Other" });
        db.SaveChanges();
        _notificationId = note.NotificationId;
        _reporter = await Login("rina.reporter@cylog.test");
        _staff = await Login(staff.Email);
    }

    [OneTimeTearDown]
    public async Task Stop()
    {
        _reporter?.Dispose();
        _staff?.Dispose();
        if (_app != null) await _app.DisposeAsync();
        _directory.Delete(true);
    }

    private HttpClient Client() => new(new HttpClientHandler { AllowAutoRedirect = false })
        { BaseAddress = new Uri(_app.Urls.Single()) };

    private async Task<HttpClient> Login(string email)
    {
        var client = Client();
        var result = await client.PostAsJsonAsync("/api/auth/login", new { email, password = AuthSeeder.DefaultSeedPassword });
        result.EnsureSuccessStatusCode();
        Assert.That(result.Headers.GetValues("Set-Cookie").Single(), Does.StartWith("cylog_session="));
        return client;
    }

    private static async Task<ErrorResponse> AssertError(HttpResponseMessage result, HttpStatusCode status, string code)
    {
        Assert.That(result.StatusCode, Is.EqualTo(status));
        Assert.That(result.Headers.Location, Is.Null);
        Assert.That(result.Content.Headers.ContentType?.MediaType, Is.EqualTo("application/json"));
        var error = await result.Content.ReadFromJsonAsync<ErrorResponse>();
        Assert.That(error!.Error.Code, Is.EqualTo(code));
        return error;
    }

    [TestCase("POST", "incidents/1/closure-review")]
    [TestCase("GET", "dashboard/summary")]
    [TestCase("GET", "incidents/export")]
    [TestCase("GET", "incidents/1/history")]
    [TestCase("PUT", "incidents/1/assignment")]
    [TestCase("GET", "incidents")]
    [TestCase("GET", "incidents/1/notes")]
    [TestCase("PATCH", "notifications/{id}/read")]
    [TestCase("PATCH", "incidents/1/phishing-review")]
    public async Task HeadersCannotAuthenticateOrElevate(string method, string route)
    {
        using var anonymous = Client();
        async Task<HttpResponseMessage> Send(HttpClient client)
        {
            var path = "/api/" + route.Replace("{id}", _notificationId.ToString());
            using var request = new HttpRequestMessage(new HttpMethod(method), path);
            if (method != "GET") request.Content = JsonContent.Create(new { });
            request.Headers.Add("X-User-Id", "2");
            request.Headers.Add("X-User-Role", "Administrator");
            return await client.SendAsync(request);
        }

        await AssertError(await Send(anonymous), HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        using var response = await Send(_reporter);
        if (route == "incidents")
        {
            // Reporters may list their own reports. A staff report must never appear.
            var list = await response.Content.ReadFromJsonAsync<FilteredIncidentListResponse>();
            Assert.That(response.IsSuccessStatusCode, Is.True);
            Assert.That(list!.Items.Select(i => i.IncidentId), Does.Contain(1).And.Not.Contain(3));
        }
        else
            await AssertError(response, HttpStatusCode.Forbidden, "FORBIDDEN");
    }

    [Test]
    public async Task ExpiredCookieReturnsJsonAndValidCookieSlides()
    {
        using var client = Client();
        var result = await client.PostAsJsonAsync("/api/auth/login",
            new { email = "rina.reporter@cylog.test", password = AuthSeeder.DefaultSeedPassword });
        var options = _app.Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get("Cookies");
        var value = result.Headers.GetValues("Set-Cookie").Single().Split(';')[0].Split('=', 2)[1];
        var ticket = options.TicketDataFormat.Unprotect(value)!;
        Assert.That(ticket.Properties.ExpiresUtc - ticket.Properties.IssuedUtc, Is.EqualTo(TimeSpan.FromMinutes(30)));
        var renewed = await client.GetAsync("/api/auth/me");
        Assert.That(renewed.Headers.Contains("Set-Cookie"), Is.True);
        ticket.Properties.IssuedUtc = DateTimeOffset.UtcNow.AddMinutes(-31);
        ticket.Properties.ExpiresUtc = ticket.Properties.IssuedUtc.Value.AddMinutes(30);
        using var expired = Client();
        expired.DefaultRequestHeaders.Add("Cookie", "cylog_session=" + options.TicketDataFormat.Protect(ticket));
        await AssertError(await expired.GetAsync("/api/incidents"), HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
    }

    [Test]
    public async Task FR011_ConvertHighRiskAnalysis_ControllerReturns201AndLinksAnalysisAndHistory()
    {
        using var scope = _app.Services.CreateScope();
        var _db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var analysis = await _reporter.PostAsJsonAsync("/api/phishing/analyze", new PhishingAnalyzeRequest
        {
            Sender = "alerts@micros0ft-login.com",
            Subject = "URGENT action required",
            Body = "Dear user, verify your password immediately at http://tinyurl.com/reset123."
        });
        var analyzed = (await analysis.Content.ReadFromJsonAsync<PhishingAnalyzeResponse>())!;
        Assert.That(analyzed.RiskLevel, Is.EqualTo("High"));
        var url = $"/api/phishing/{analyzed.AnalysisId}/convert";
        var result = await _reporter.PostAsJsonAsync(url, new { });
        Assert.That(result.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        var payload = await result.Content.ReadFromJsonAsync<PhishingConvertResponse>();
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
        Assert.That(_db.IncidentHistories.Where(h => h.IncidentId == payload.IncidentId)
            .All(h => h.ChangedBy == _reporterId), Is.True);
        Assert.That(_db.Notifications.Any(n => n.IncidentId == payload.IncidentId), Is.True);
        await AssertError(await _reporter.PostAsJsonAsync(url, new { }), HttpStatusCode.Conflict, "CONFLICT");
    }

    [Test]
    public async Task ConcurrentConversionRollsBackIncidentAndSideEffects()
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var analysis = await _staff.PostAsJsonAsync("/api/phishing/analyze", new { body = "A routine team email." });
        var id = (await analysis.Content.ReadFromJsonAsync<PhishingAnalyzeResponse>())!.AnalysisId;
        var before = (db.Incidents.Count(), db.IncidentHistories.Count(), db.Notifications.Count());
        // Simulate a stale token by making the link update affect zero rows.
        db.Database.ExecuteSqlRaw("CREATE TRIGGER stale BEFORE UPDATE ON phishing_analyses BEGIN SELECT RAISE(IGNORE); END");
        try
        {
            var result = await _staff.PostAsJsonAsync($"/api/phishing/{id}/convert", new { });
            await AssertError(result, HttpStatusCode.Conflict, "CONFLICT");
            Assert.That((db.Incidents.Count(), db.IncidentHistories.Count(), db.Notifications.Count()), Is.EqualTo(before));
        }
        finally
        {
            db.Database.ExecuteSqlRaw("DROP TRIGGER stale");
        }
    }

    [Test]
    public async Task ExistingSessionHonorsRoleChangesAndDeactivation()
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = db.Users.Single(u => u.Email == "tina.tech@cylog.test");
        using var client = await Login(user.Email);
        try
        {
            Assert.That((await client.GetAsync("/api/dashboard/summary")).StatusCode, Is.EqualTo(HttpStatusCode.OK));
            user.Role = "Reporter";
            db.SaveChanges();
            await AssertError(await client.GetAsync("/api/dashboard/summary"), HttpStatusCode.Forbidden, "FORBIDDEN");
            user.Role = "Unknown";
            db.SaveChanges();
            await AssertError(await client.GetAsync("/api/incidents"), HttpStatusCode.Forbidden, "FORBIDDEN");
            user.IsActive = false;
            db.SaveChanges();
            await AssertError(await client.GetAsync("/api/incidents"), HttpStatusCode.Unauthorized, "UNAUTHENTICATED");
        }
        finally
        {
            user.IsActive = true;
            user.Role = "IT Staff";
            db.SaveChanges();
        }
    }

    [Test]
    public async Task AdminCannotEditClosedIncident()
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var incident = new Incident { ReportedBy = _reporterId, Status = "Closed", Type = "Other", Severity = "Low" };
        db.Incidents.Add(incident);
        db.SaveChanges();
        using var admin = await Login("alex.admin@cylog.test");
        var response = await admin.PostAsJsonAsync($"/api/incidents/{incident.IncidentId}/notes", new { note_text = "Late edit" });
        var error = await AssertError(response, HttpStatusCode.Forbidden, "FORBIDDEN");
        Assert.That(error.Error.Message, Is.EqualTo("Closed incidents are read-only."));
        Assert.That(db.IncidentNotes.Any(n => n.IncidentId == incident.IncidentId), Is.False);
    }

    [Test]
    public void ConcurrentIncidentUpdateRejectsStaleVersion()
    {
        using var first = _app.Services.CreateScope();
        using var second = _app.Services.CreateScope();
        var db = first.ServiceProvider.GetRequiredService<AppDbContext>();
        var stale = second.ServiceProvider.GetRequiredService<AppDbContext>();
        var incident = new Incident { ReportedBy = _reporterId, Type = "Other", Severity = "Low" };
        db.Incidents.Add(incident);
        db.SaveChanges();
        var copy = stale.Incidents.Single(i => i.IncidentId == incident.IncidentId);
        incident.Severity = "Medium";
        db.SaveChanges();
        copy.Severity = "High";
        Assert.Throws<DbUpdateConcurrencyException>(() => stale.SaveChanges());
        db.Entry(incident).Reload();
        Assert.That(incident.Severity, Is.EqualTo("Medium"));
    }

    [Test]
    public async Task HealthIsPublicAndDoesNotExposeConnectionDetails()
    {
        using var client = Client();
        using var response = await client.GetAsync("/api/health");
        Assert.That(response.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(await response.Content.ReadAsStringAsync(), Is.EqualTo("{\"status\":\"healthy\"}"));
        Assert.That(response.Headers.CacheControl?.NoStore, Is.True);
    }

    [Test]
    public async Task StaleAndUnversionedEditsCannotOverwriteAnAssignmentOrEmitSideEffects()
    {
        using var scope = _app.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var incident = new Incident { ReportedBy = _reporterId, Type = "Malware", Severity = "High" };
        db.Incidents.Add(incident);
        db.SaveChanges();
        var url = $"/api/incidents/{incident.IncidentId}";
        using var admin = await Login("alex.admin@cylog.test");
        using var first = await admin.GetAsync(url);
        using var second = await _staff.GetAsync(url);
        Assert.That(first.Headers.ETag, Is.Not.Null);
        Assert.That(second.Headers.ETag, Is.EqualTo(first.Headers.ETag));

        async Task<HttpResponseMessage> Assign(HttpClient client, HttpResponseMessage? snapshot, int userId)
        {
            using var request = new HttpRequestMessage(HttpMethod.Put, url + "/assignment")
                { Content = JsonContent.Create(new { assigned_to = userId }) };
            if (snapshot != null) request.Headers.IfMatch.Add(snapshot.Headers.ETag!);
            return await client.SendAsync(request);
        }

        using var saved = await Assign(admin, first, 4);
        Assert.That(saved.StatusCode, Is.EqualTo(HttpStatusCode.OK));
        Assert.That(saved.Headers.ETag, Is.Not.EqualTo(first.Headers.ETag));
        await AssertError(await Assign(_staff, second, 5), HttpStatusCode.Conflict, "CONFLICT");
        await AssertError(await Assign(_staff, null, 5), HttpStatusCode.Conflict, "CONFLICT");
        db.Entry(incident).Reload();
        Assert.That(incident.AssignedTo, Is.EqualTo(4));
        Assert.That(db.IncidentHistories.Count(h => h.IncidentId == incident.IncidentId), Is.EqualTo(1));
        Assert.That(db.Notifications.Count(n => n.IncidentId == incident.IncidentId), Is.EqualTo(1));

        using var note = new HttpRequestMessage(HttpMethod.Post, url + "/notes")
            { Content = JsonContent.Create(new { note_text = "Investigation started" }) };
        note.Headers.IfMatch.Add(saved.Headers.ETag!);
        using var added = await _staff.SendAsync(note);
        Assert.That(added.StatusCode, Is.EqualTo(HttpStatusCode.Created));
        Assert.That(added.Headers.ETag, Is.Not.EqualTo(saved.Headers.ETag));
        await AssertError(await Assign(admin, saved, 5), HttpStatusCode.Conflict, "CONFLICT");
        using var retry = await Assign(admin, added, 5);
        Assert.That(retry.StatusCode, Is.EqualTo(HttpStatusCode.OK));
    }
}
