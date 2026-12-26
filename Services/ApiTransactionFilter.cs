using CyLog.Controllers;
using CyLog.Data;
using CyLog.Models.DTOs;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace CyLog.Services;

// Keep authorization checks, incident changes, audit rows and notifications in one unit of work.
// Auth handles failed-login counters separately, including on unsuccessful responses.
public sealed class ApiTransactionFilter(AppDbContext db, NotificationService notifications) : IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var request = context.HttpContext.Request;
        if (!request.Path.StartsWithSegments("/api") || context.Controller is AuthController ||
            HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method))
        {
            await next();
            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(request.HttpContext.RequestAborted);
        var action = await next();
        if (action.Exception is DbUpdateConcurrencyException)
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
        notifications.SendPendingEmails();
    }
}
