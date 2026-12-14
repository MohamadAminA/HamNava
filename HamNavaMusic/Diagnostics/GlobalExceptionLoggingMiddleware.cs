using System.Security.Claims;
using HamNavaMusic.Application.Common;

namespace HamNavaMusic.Diagnostics;

public class GlobalExceptionLoggingMiddleware(
    RequestDelegate next,
    ILogger<GlobalExceptionLoggingMiddleware> logger)
{
    private readonly RequestDelegate _next = next;
    private readonly ILogger<GlobalExceptionLoggingMiddleware> _logger = logger;

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (Exception ex)
        {
            LogUnhandledException(context, ex);
            throw;
        }
    }

    private void LogUnhandledException(HttpContext context, Exception ex)
    {
        var location = DiagnosticCallContext.ExtractErrorLocation(ex);
        var serviceInvocation = DiagnosticCallContext.ExtractInvocation(ex);
        var actionSnapshot = context.Items[DiagnosticActionFilter.HttpContextItemKey] as ActionDiagnosticSnapshot;

        var userId = context.User.FindFirstValue(ClaimTypes.NameIdentifier);
        var userRole = context.User.FindFirstValue(ClaimTypes.Role);
        var userPhone = context.User.FindFirstValue(ClaimTypes.MobilePhone);

        var serviceLocation = serviceInvocation is not null
            ? $"{serviceInvocation.ClassName}.{serviceInvocation.MethodName}"
            : location.Summary;

        using (_logger.BeginScope(new Dictionary<string, object?>
        {
            ["ErrorClass"] = location.ClassName,
            ["ErrorMethod"] = location.MethodName,
            ["ErrorFile"] = location.FilePath,
            ["ErrorLine"] = location.LineNumber,
            ["ErrorColumn"] = location.ColumnNumber,
            ["ServiceClass"] = serviceInvocation?.ClassName,
            ["ServiceMethod"] = serviceInvocation?.MethodName,
            ["ServiceParametersJson"] = serviceInvocation?.ParametersJson,
            ["ActionParametersJson"] = actionSnapshot?.ActionParametersJson,
            ["UserId"] = userId,
            ["UserRole"] = userRole,
            ["UserPhone"] = userPhone,
            ["TraceIdentifier"] = context.TraceIdentifier
        }))
        {
            _logger.LogError(
                ex,
                "Unhandled error at {ErrorLocation} | ServiceCall={ServiceLocation} | Action={ActionLocation} | Path={RequestMethod} {RequestPath} | ServiceParameters={@ServiceParameters} | ActionParameters={@ActionParameters} | Query={@QueryParameters}",
                location.Summary,
                serviceLocation,
                actionSnapshot?.ActionLocation,
                context.Request.Method,
                context.Request.Path.Value ?? "/",
                serviceInvocation?.Parameters,
                actionSnapshot?.ActionParameters,
                actionSnapshot?.QueryParameters ?? context.Request.Query.ToDictionary(q => q.Key, q => (string?)q.Value.ToString(), StringComparer.Ordinal));
        }
    }
}
