using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.ExceptionServices;
using HamNavaMusic.Application.Common;

namespace HamNavaMusic.Infrastructure.Diagnostics;

public class DiagnosticServiceProxy<TInterface> : DispatchProxy where TInterface : class
{
    private TInterface _inner = null!;
    private string _implementationName = typeof(TInterface).Name;

    private static readonly ConcurrentDictionary<Type, MethodInfo> WrapTaskWithResultMethods = new();
    private static readonly MethodInfo WrapGenericDefinition = typeof(DiagnosticServiceProxy<TInterface>)
        .GetMethod(nameof(WrapTaskWithResultAsync), BindingFlags.NonPublic | BindingFlags.Static)!;

    public static TInterface Create(TInterface inner)
    {
        var proxy = Create<TInterface, DiagnosticServiceProxy<TInterface>>();
        var typed = (DiagnosticServiceProxy<TInterface>)(object)proxy;
        typed._inner = inner;
        typed._implementationName = inner.GetType().FullName ?? inner.GetType().Name;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        if (targetMethod is null)
            throw new ArgumentNullException(nameof(targetMethod));

        var capturedParams = DiagnosticCallContext.CaptureParameters(targetMethod, args);

        object? result;
        try
        {
            result = targetMethod.Invoke(_inner, args);
        }
        catch (TargetInvocationException tie) when (tie.InnerException is not null)
        {
            DiagnosticCallContext.AttachInvocationIfMissing(
                tie.InnerException,
                _implementationName,
                targetMethod.Name,
                capturedParams);
            ExceptionDispatchInfo.Capture(tie.InnerException).Throw();
            throw;
        }
        catch (Exception ex)
        {
            DiagnosticCallContext.AttachInvocationIfMissing(
                ex,
                _implementationName,
                targetMethod.Name,
                capturedParams);
            throw;
        }

        if (result is null)
            return null;

        var returnType = targetMethod.ReturnType;
        if (returnType == typeof(Task))
        {
            return WrapTaskAsync((Task)result, _implementationName, targetMethod.Name, capturedParams);
        }

        if (returnType.IsGenericType && returnType.GetGenericTypeDefinition() == typeof(Task<>))
        {
            var resultType = returnType.GetGenericArguments()[0];
            var wrapper = WrapTaskWithResultMethods.GetOrAdd(
                resultType,
                t => WrapGenericDefinition.MakeGenericMethod(t));
            return wrapper.Invoke(null, [result, _implementationName, targetMethod.Name, capturedParams]);
        }

        return result;
    }

    private static async Task WrapTaskAsync(
        Task task,
        string className,
        string methodName,
        Dictionary<string, object?> parameters)
    {
        try
        {
            await task.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            DiagnosticCallContext.AttachInvocationIfMissing(ex, className, methodName, parameters);
            throw;
        }
    }

    private static async Task<TResult> WrapTaskWithResultAsync<TResult>(
        Task<TResult> task,
        string className,
        string methodName,
        Dictionary<string, object?> parameters)
    {
        try
        {
            return await task.ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            DiagnosticCallContext.AttachInvocationIfMissing(ex, className, methodName, parameters);
            throw;
        }
    }
}
