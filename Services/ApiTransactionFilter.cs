using CyLog.Controllers;
using CyLog.Data;
using CyLog.Models.DTOs;
using CyLog.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CyLog.Services;

// Keep authorization checks, incident changes, audit rows and notifications in one unit of work.
// Auth handles failed-login counters separately, including on unsuccessful responses.
public sealed class ApiTransactionFilter(AppDbContext db, NotificationService notifications) : IAsyncActionFilter
{
    private static string Version(Incident incident) =>
        $"\"{incident.IncidentId:x}-{incident.UpdatedAt.Ticks:x}\"";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var request = context.HttpContext.Request;
        if (!request.Path.StartsWithSegments("/api") || context.Controller is AuthController ||
            HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
        {
            var read = await next();
            if (context.Controller is IncidentController && read.Result is OkObjectResult &&
                context.ActionArguments["id"] is int readId &&
                db.Incidents.Local.FindEntry(readId)?.Entity is { } detail)
                context.HttpContext.Response.Headers.ETag = Version(detail);
            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(request.HttpContext.RequestAborted);
        // Validate after service authorization, before EF writes. The EF concurrency
        // token also covers another transaction committing between read and save.
        bool editing = request.Path.StartsWithSegments("/api/incidents") &&
            context.ActionArguments.ContainsKey("id");
        Incident? incident = null;
        bool stale = false;
        void CheckVersion(object? sender, SavingChangesEventArgs args)
        {
            if (stale) throw new DbUpdateConcurrencyException();
        }

        if (editing && context.ActionArguments["id"] is int id)
        {
            incident = await db.Incidents.FindAsync([id], request.HttpContext.RequestAborted);
            stale = incident != null && request.Headers.IfMatch.ToString() != Version(incident);
            db.SavingChanges += CheckVersion;
        }

        ActionExecutedContext action;
        try { action = await next(); }
        finally { db.SavingChanges -= CheckVersion; }
        if (action.Exception is DbUpdateConcurrencyException || (stale && action.Result is OkObjectResult))
        {
            action.ExceptionHandled = true;
            action.Result = new ConflictObjectResult(new ErrorResponse
            {
                Error = { Code = "CONFLICT", Message = "This record has changed. Refresh and try again." }
            });
            return;
        }

        if (action.Exception != null || action.Canceled ||
            action.Result is IStatusCodeActionResult { StatusCode: >= 400 })
            return;

        await transaction.CommitAsync(request.HttpContext.RequestAborted);
        if (incident != null)
            context.HttpContext.Response.Headers.ETag = Version(incident);
        notifications.SendPendingEmails();
    }
}
