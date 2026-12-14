using HamNavaMusic.Application.Common;
using HamNavaMusic.Infrastructure.Diagnostics;
using Xunit;

namespace HamNavaMusic.Tests;

public class DiagnosticCaptureTests
{
    public interface ISampleDiagnosticTarget
    {
        Task<int> FailAsync(int studentId, string note, CancellationToken ct = default);
        string FailSync(string code, decimal amount);
    }

    private sealed class SampleDiagnosticTarget : ISampleDiagnosticTarget
    {
        public async Task<int> FailAsync(int studentId, string note, CancellationToken ct = default)
        {
            await Task.Yield();
            throw new InvalidOperationException($"Boom for {studentId}: {note}");
        }

        public string FailSync(string code, decimal amount)
        {
            throw new ArgumentException($"Invalid {code} / {amount}");
        }
    }

    [Fact]
    public async Task Proxy_CapturesAsyncParametersAndLocation_OnException()
    {
        var proxy = DiagnosticServiceProxy<ISampleDiagnosticTarget>.Create(new SampleDiagnosticTarget());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            proxy.FailAsync(42, "تمرین گام دو ماژور", CancellationToken.None));

        var invocation = DiagnosticCallContext.ExtractInvocation(ex);
        Assert.NotNull(invocation);
        Assert.Equal(nameof(ISampleDiagnosticTarget.FailAsync), invocation!.MethodName);
        Assert.Equal(42, invocation.Parameters["studentId"]);
        Assert.Equal("تمرین گام دو ماژور", invocation.Parameters["note"]);

        var location = DiagnosticCallContext.ExtractErrorLocation(ex);
        Assert.Contains(nameof(SampleDiagnosticTarget), location.ClassName);
        Assert.Equal(nameof(SampleDiagnosticTarget.FailAsync), location.MethodName);
        Assert.True(location.LineNumber > 0);
    }

    [Fact]
    public void Proxy_CapturesSyncParameters_OnException()
    {
        var proxy = DiagnosticServiceProxy<ISampleDiagnosticTarget>.Create(new SampleDiagnosticTarget());

        var ex = Assert.Throws<ArgumentException>(() => proxy.FailSync("NAVA20", 150000m));

        var invocation = DiagnosticCallContext.ExtractInvocation(ex);
        Assert.NotNull(invocation);
        Assert.Equal(nameof(ISampleDiagnosticTarget.FailSync), invocation!.MethodName);
        Assert.Equal("NAVA20", invocation.Parameters["code"]);
        Assert.Equal(150000m, invocation.Parameters["amount"]);
    }
}
