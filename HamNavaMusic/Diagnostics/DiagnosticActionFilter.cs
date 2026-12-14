using System.Security.Claims;
using HamNavaMusic.Application.Common;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;

namespace HamNavaMusic.Diagnostics;

public sealed record ActionDiagnosticSnapshot(
    string ControllerName,
    string ActionName,
    string ActionLocation,
    string HttpMethod,
    string RequestPath,
    string? QueryString,
    Dictionary<string, object?> ActionParameters,
    string ActionParametersJson,
    Dictionary<string, string?> RouteValues,
    Dictionary<string, string?> QueryParameters);

public class DiagnosticActionFilter(ILogger<DiagnosticActionFilter> logger) : IAsyncActionFilter
{
    public const string HttpContextItemKey = "HamNava.ActionDiagnosticSnapshot";
    private readonly ILogger<DiagnosticActionFilter> _logger = logger;

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var descriptor = context.ActionDescriptor as ControllerActionDescriptor;
        var controllerName = descriptor?.ControllerTypeInfo.FullName ?? descriptor?.ControllerName ?? "UnknownController";
        var actionName = descriptor?.ActionName ?? context.ActionDescriptor.DisplayName ?? "UnknownAction";
        var actionLocation = $"{controllerName}.{actionName}";

        var capturedArgs = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var kv in context.ActionArguments)
        {
            capturedArgs[kv.Key] = DiagnosticCallContext.SanitizeValue(kv.Value);
        }

        var routeValues = context.RouteData.Values
            .ToDictionary(kv => kv.Key, kv => kv.Value?.ToString(), StringComparer.Ordinal);

        var queryParams = context.HttpContext.Request.Query
            .ToDictionary(kv => kv.Key, kv => (string?)kv.Value.ToString(), StringComparer.Ordinal);

        var snapshot = new ActionDiagnosticSnapshot(
            controllerName,
            actionName,
            actionLocation,
            context.HttpContext.Request.Method,
            context.HttpContext.Request.Path.Value ?? "/",
            context.HttpContext.Request.QueryString.HasValue ? context.HttpContext.Request.QueryString.Value : null,
            capturedArgs,
            DiagnosticCallContext.SerializeToJson(capturedArgs),
            routeValues,
            queryParams);

        context.HttpContext.Items[HttpContextItemKey] = snapshot;

        if (!context.ModelState.IsValid)
        {
            var validationErrors = context.ModelState
                .Where(m => m.Value?.Errors.Count > 0)
                .ToDictionary(
                    m => m.Key,
                    m => m.Value!.Errors.Select(e => e.ErrorMessage).ToArray(),
                    StringComparer.Ordinal);

            _logger.LogWarning(
                "ModelState validation failed at {ActionLocation} | Method={HttpMethod} Path={RequestPath} UserId={UserId} ValidationErrors={@ValidationErrors} ActionParameters={@ActionParameters}",
                actionLocation,
                snapshot.HttpMethod,
                snapshot.RequestPath,
                context.HttpContext.User.FindFirstValue(ClaimTypes.NameIdentifier),
                validationErrors,
                snapshot.ActionParameters);
        }

        using (_logger.BeginScope(new Dictionary<string, object?>
        {
            ["ActionLocation"] = actionLocation,
            ["ActionParametersJson"] = snapshot.ActionParametersJson
        }))
        {
            var executed = await next();

            if (executed.Exception is not null && !executed.ExceptionHandled)
            {
                DiagnosticCallContext.AttachInvocationIfMissing(
                    executed.Exception,
                    controllerName,
                    actionName,
                    capturedArgs);
            }
        }
    }
}
