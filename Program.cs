using Microsoft.AspNetCore.Authentication;
using CyLog.Data;
using CyLog.Models.DTOs;
using CyLog.Services;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace CyLog
{
    public class Program
    {
        public static void Main(string[] args)
        {
            BuildApp(args).Run();
        }

        public static WebApplication BuildApp(string[] args)
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                Args = args,
                ApplicationName = typeof(Program).Assembly.GetName().Name
            });

            // Add services to the container.
            builder.Services.AddControllersWithViews(options => options.Filters.Add<ApiTransactionFilter>());

            var connection = builder.Configuration.GetConnectionString("DefaultConnection");
            bool testing = builder.Environment.IsEnvironment("Testing");
            if (testing)
            {
                builder.Services.AddDbContext<AppDbContext>(options =>
                    options.UseSqlite(connection ?? throw new InvalidOperationException("A test database is required.")));
            }
            else
            {
                if (string.IsNullOrWhiteSpace(connection))
                    connection = builder.Configuration["DATABASE_URL"];
                var postgres = PostgresConnectionHelper.NormalizeConnectionString(connection ?? string.Empty);
                // API actions own their transactions. Retrying individual commands would be unsafe.
                builder.Services.AddDbContext<AppDbContext>(options => options.UseNpgsql(postgres));
            }

            // FR-001, FR-002: cookie session authentication (30-minute inactivity timeout)
            builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
                .AddCookie(options =>
                {
                    options.Cookie.Name = "cylog_session";
                    options.Cookie.HttpOnly = true;
                    options.Cookie.SameSite = SameSiteMode.Lax;
                    options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                    options.ExpireTimeSpan = TimeSpan.FromMinutes(30);
                    options.SlidingExpiration = true;
                    // Renew on each authenticated request for a full 30 minutes of inactivity.
                    options.Events.OnValidatePrincipal = context =>
                    {
                        var users = context.HttpContext.RequestServices.GetRequiredService<CurrentUserService>();
                        var user = users.GetCurrentUser(context.Principal);
                        if (user == null)
                        {
                            context.RejectPrincipal();
                        }
                        else
                        {
                            context.ReplacePrincipal(users.BuildClaimsPrincipal(user));
                            context.ShouldRenew = true;
                        }
                        return Task.CompletedTask;
                    };
                    options.Events.OnRedirectToLogin = context =>
                    {
                        if (context.Request.Path.StartsWithSegments("/api"))
                        {
                            context.Response.StatusCode = 401;
                            ErrorResponse body = new ErrorResponse();
                            body.Error.Code = "UNAUTHENTICATED";
                            body.Error.Message = "You must be logged in.";
                            return context.Response.WriteAsJsonAsync(body);
                        }
                        context.Response.Redirect(context.RedirectUri);
                        return Task.CompletedTask;
                    };
                    options.Events.OnRedirectToAccessDenied = context =>
                    {
                        if (context.Request.Path.StartsWithSegments("/api"))
                        {
                            context.Response.StatusCode = 403;
                            ErrorResponse body = new ErrorResponse();
                            body.Error.Code = "FORBIDDEN";
                            body.Error.Message = "You do not have permission to view this page.";
                            return context.Response.WriteAsJsonAsync(body);
                        }
                        context.Response.Redirect(context.RedirectUri);
                        return Task.CompletedTask;
                    };
                });

            // FR-001, FR-002, FR-003
            builder.Services.AddScoped<CurrentUserService>();
            builder.Services.AddScoped<AuthService>();
            builder.Services.AddScoped<UserService>();
            builder.Services.AddScoped<IncidentService>();

            // FR-004, FR-005, FR-006
            builder.Services.AddScoped<IncidentLifecycleService>();

            // FR-007
            builder.Services.AddScoped<IncidentHistoryService>();

            // FR-008
            builder.Services.AddScoped<IncidentListService>();

            // FR-009
            builder.Services.AddScoped<IncidentExportService>();

            // FR-012
            builder.Services.AddScoped<DashboardService>();

            // FR-018
            builder.Services.AddScoped<NotificationService>();

            // Register phishing analyzer and FR-010, FR-013, FR-015, FR-016 services
            builder.Services.AddScoped<IPhishingAnalyzer, PhishingAnalyzer>();
            builder.Services.AddScoped<PhishingService>();
            if (!testing) builder.Services.AddHostedService<PhishingRetryWorker>();
            builder.Services.AddScoped<ClosureService>();
            builder.Services.AddScoped<IncidentNoteService>();

            // FR-014: Reporter fix confirmation
            builder.Services.AddScoped<ReporterFeedbackService>();

            // FR-017: Response checklists per incident type
            builder.Services.AddScoped<ChecklistService>();

            // FR-019: Response targets & overdue tracking
            builder.Services.AddScoped<ResponseTargetCalculator>();

            var app = builder.Build();

            // PostgreSQL schema and sample data changes require explicit opt-in.
            bool migrate = builder.Configuration.GetValue<bool>("Database:ApplyMigrations");
            bool seed = testing || builder.Configuration.GetValue<bool>("Database:SeedSampleData");
            if (seed || migrate)
            {
                using var scope = app.Services.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                if (testing)
                    db.Database.EnsureCreated();
                else if (migrate)
                    db.Database.Migrate();

                if (seed)
                {
                    DbSeeder.Seed(db);
                    AuthSeeder.SeedPasswords(db);
                }
            }

            // Configure the HTTP request pipeline.
            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Home/Error");
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                app.UseHsts();
            }

            app.UseHttpsRedirection();
            // JS modules (ui.js, pages/*.js) are imported without a ?v= hash, so force the browser
            // to revalidate scripts/styles (cheap 304 via ETag) instead of reusing stale cached copies.
            app.UseStaticFiles(new StaticFileOptions
            {
                OnPrepareResponse = ctx =>
                {
                    string path = ctx.File.Name;
                    if (path.EndsWith(".js", StringComparison.OrdinalIgnoreCase) ||
                        path.EndsWith(".css", StringComparison.OrdinalIgnoreCase))
                    {
                        ctx.Context.Response.Headers["Cache-Control"] = "no-cache";
                    }
                }
            });
            app.UseRouting();

            app.UseAuthentication();
            app.Use(async (context, next) =>
            {
                context.Response.OnStarting(() =>
                {
                    if (context.Response.StatusCode == StatusCodes.Status403Forbidden)
                    {
                        // Do not include request bodies, query strings or raw paths in security logs.
                        var route = (context.GetEndpoint() as RouteEndpoint)?.RoutePattern.RawText;
                        var actor = context.User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value;
                        app.Logger.LogWarning(new EventId(403, "AccessDenied"),
                            "Access denied for user {UserId} on {Method} {Route} resource {ResourceId}",
                            actor, context.Request.Method, route, context.Request.RouteValues["id"]);
                    }
                    return Task.CompletedTask;
                });
                await next();
            });
            app.UseAuthorization();

            app.Use(async (context, next) =>
            {
                if (context.Request.Path.StartsWithSegments("/api") &&
                    context.GetEndpoint()?.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>() == null)
                {
                    if (context.User.Identity?.IsAuthenticated != true)
                    {
                        await context.ChallengeAsync();
                        return;
                    }
                    if (!context.User.IsInRole("Reporter") && !context.User.IsInRole("IT Staff") &&
                        !context.User.IsInRole("Administrator"))
                    {
                        await context.ForbidAsync();
                        return;
                    }
                }
                await next();
            });

            app.MapGet("/api/health", async (AppDbContext db, HttpContext http) =>
            {
                http.Response.Headers.CacheControl = "no-store";
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted);
                timeout.CancelAfter(TimeSpan.FromSeconds(3));
                try
                {
                    // Exercise a real application table, even when it contains no rows.
                    await db.Incidents.AnyAsync(timeout.Token);
                    return Results.Json(new { status = "healthy" });
                }
                catch (Exception) when (!http.RequestAborted.IsCancellationRequested)
                {
                    return Results.Json(new { status = "unavailable" }, statusCode: 503);
                }
            }).AllowAnonymous();

            app.MapStaticAssets();
            app.MapControllers();
            app.MapControllerRoute(
                name: "default",
                pattern: "{controller}/{action}/{id?}")
                .WithStaticAssets();

            return app;
        }
    }
}
