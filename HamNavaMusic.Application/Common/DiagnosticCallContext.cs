using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace HamNavaMusic.Application.Common;

public sealed record DiagnosticInvocationRecord(
    string ClassName,
    string MethodName,
    Dictionary<string, object?> Parameters,
    string ParametersJson);

public sealed record ErrorLocationInfo(
    string ClassName,
    string MethodName,
    string? FilePath,
    int LineNumber,
    int ColumnNumber,
    string Summary);

public static class DiagnosticCallContext
{
    public const string ExceptionDataKey = "HamNava.DiagnosticInvocation";

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        ReferenceHandler = ReferenceHandler.IgnoreCycles,
        MaxDepth = 8,
        WriteIndented = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.Never
    };

    public static Dictionary<string, object?> CaptureParameters(MethodInfo method, object?[]? args)
    {
        var result = new Dictionary<string, object?>(StringComparer.Ordinal);
        var parameters = method.GetParameters();
        if (args is null || parameters.Length == 0)
            return result;

        for (var i = 0; i < parameters.Length && i < args.Length; i++)
        {
            var name = parameters[i].Name ?? $"arg{i}";
            result[name] = SanitizeValue(args[i]);
        }

        return result;
    }

    public static object? SanitizeValue(object? value)
    {
        if (value is null)
            return null;

        if (value is CancellationToken)
            return "<CancellationToken>";

        if (value is Stream s)
            return new { Type = s.GetType().Name, CanRead = s.CanRead, Length = s.CanSeek ? s.Length : (long?)null };

        if (value is Delegate or Type or Assembly)
            return value.ToString();

        var type = value.GetType();
        if (type.FullName == "Microsoft.AspNetCore.Http.FormFile" ||
            type.GetInterface("Microsoft.AspNetCore.Http.IFormFile") is not null)
        {
            return new
            {
                FileName = type.GetProperty("FileName")?.GetValue(value),
                Length = type.GetProperty("Length")?.GetValue(value),
                ContentType = type.GetProperty("ContentType")?.GetValue(value)
            };
        }

        if (type.IsPrimitive || value is string or decimal or DateTime or DateTimeOffset or DateOnly or TimeOnly or Guid || type.IsEnum)
            return value is Enum ? value.ToString() : value;

        try
        {
            var json = JsonSerializer.Serialize(value, SerializerOptions);
            using var doc = JsonDocument.Parse(json);
            return ConvertJsonElement(doc.RootElement);
        }
        catch
        {
            return value.ToString();
        }
    }

    private static object? ConvertJsonElement(JsonElement el) => el.ValueKind switch
    {
        JsonValueKind.Object => el.EnumerateObject()
            .ToDictionary(p => p.Name, p => ConvertJsonElement(p.Value), StringComparer.Ordinal),
        JsonValueKind.Array => el.EnumerateArray().Select(ConvertJsonElement).ToList(),
        JsonValueKind.String => el.GetString(),
        JsonValueKind.Number => el.TryGetInt64(out var l) ? l : el.TryGetDecimal(out var d) ? d : el.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Null or JsonValueKind.Undefined => null,
        _ => el.ToString()
    };

    public static string SerializeToJson(object? value)
    {
        try
        {
            return JsonSerializer.Serialize(value, SerializerOptions);
        }
        catch
        {
            return value?.ToString() ?? "null";
        }
    }

    public static void AttachInvocationIfMissing(Exception exception, string className, string methodName, Dictionary<string, object?> parameters)
    {
        if (exception.Data.Contains(ExceptionDataKey))
            return;

        exception.Data[ExceptionDataKey] = new DiagnosticInvocationRecord(
            className,
            methodName,
            parameters,
            SerializeToJson(parameters));
    }

    public static DiagnosticInvocationRecord? ExtractInvocation(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current.Data[ExceptionDataKey] is DiagnosticInvocationRecord record)
                return record;
        }

        return null;
    }

    public static ErrorLocationInfo ExtractErrorLocation(Exception exception)
    {
        var leaf = exception;
        while (leaf.InnerException is not null && leaf is TargetInvocationException or AggregateException)
            leaf = leaf.InnerException;

        var trace = new StackTrace(leaf, fNeedFileInfo: true);
        var frames = trace.GetFrames();
        if (frames.Length == 0)
        {
            trace = new StackTrace(exception, fNeedFileInfo: true);
            frames = trace.GetFrames();
        }

        StackFrame? bestFrame = null;
        foreach (var frame in frames)
        {
            var method = frame.GetMethod();
            var fullType = method?.DeclaringType?.FullName;
            if (string.IsNullOrWhiteSpace(fullType))
                continue;

            if (fullType.StartsWith("HamNavaMusic", StringComparison.Ordinal) &&
                !fullType.Contains("DiagnosticServiceProxy", StringComparison.Ordinal) &&
                !fullType.Contains("DiagnosticActionFilter", StringComparison.Ordinal) &&
                !fullType.Contains("GlobalExceptionLoggingMiddleware", StringComparison.Ordinal))
            {
                bestFrame = frame;
                break;
            }
        }

        bestFrame ??= frames.FirstOrDefault();
        var targetMethod = bestFrame?.GetMethod();
        var rawClassName = targetMethod?.DeclaringType?.FullName ?? "UnknownClass";
        var rawMethodName = targetMethod?.Name ?? "UnknownMethod";
        var (className, methodName) = NormalizeAsyncStateMachineName(rawClassName, rawMethodName);
        var filePath = bestFrame?.GetFileName();
        var line = bestFrame?.GetFileLineNumber() ?? 0;
        var column = bestFrame?.GetFileColumnNumber() ?? 0;
        var fileShort = string.IsNullOrWhiteSpace(filePath) ? null : Path.GetFileName(filePath);
        var summary = line > 0 && fileShort is not null
            ? $"{className}.{methodName} ({fileShort}:{line})"
            : $"{className}.{methodName}";

        return new ErrorLocationInfo(className, methodName, filePath, line, column, summary);
    }

    private static (string ClassName, string MethodName) NormalizeAsyncStateMachineName(string rawClass, string rawMethod)
    {
        // Convert compiler-generated async state machine names like "Namespace.Service+<DoWorkAsync>d__5.MoveNext"
        var plusIdx = rawClass.IndexOf("+<", StringComparison.Ordinal);
        if (plusIdx > 0 && rawMethod == "MoveNext")
        {
            var endAngle = rawClass.IndexOf('>', plusIdx + 2);
            if (endAngle > plusIdx + 2)
            {
                var cleanClass = rawClass[..plusIdx];
                var cleanMethod = rawClass[(plusIdx + 2)..endAngle];
                return (cleanClass, cleanMethod);
            }
        }

        return (rawClass, rawMethod);
    }
}
