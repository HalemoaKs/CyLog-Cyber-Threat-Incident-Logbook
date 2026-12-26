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

            // database (SQLite file next to the app, name can be changed in appsettings.json)
            string connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? "Data Source=cylog.db";
            builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlite(connectionString));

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
            builder.Services.AddScoped<ClosureService>();
            builder.Services.AddScoped<IncidentNoteService>();

            // FR-014: Reporter fix confirmation
            builder.Services.AddScoped<ReporterFeedbackService>();

            // FR-017: Response checklists per incident type
            builder.Services.AddScoped<ChecklistService>();

            // FR-019: Response targets & overdue tracking
            builder.Services.AddScoped<ResponseTargetCalculator>();

            var app = builder.Build();

            // create the database and sample data when the app starts
            // (if the models change, delete cylog.db so it gets created again)
            using (var scope = app.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                db.Database.EnsureCreated();
                DbSeeder.Seed(db);
                AuthSeeder.SeedPasswords(db);
            }

            // Configure the HTTP request pipeline.
            if (!app.Environment.IsDevelopment())
            {
                app.UseExceptionHandler("/Home/Error");
                // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
                app.UseHsts();
            }

            app.UseHttpsRedirection();
            app.UseRouting();

            app.UseAuthentication();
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

            app.MapStaticAssets();
            app.MapControllerRoute(
                name: "default",
                pattern: "{controller=Home}/{action=Index}/{id?}")
                .WithStaticAssets();

            return app;
        }
    }
}
