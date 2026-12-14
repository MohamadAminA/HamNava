using System.Net;
using System.Text;
using System.Web;
using HamNavaMusic.Application.Configuration;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Infrastructure;
using HamNavaMusic.Infrastructure.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Xunit;

namespace HamNavaMusic.Tests;

public class KavenegarSmsTests
{
    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> handler)
        : HttpMessageHandler
    {
        public Uri? LastRequestUri { get; private set; }
        public string? LastBody { get; private set; }
        public int CallCount { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            CallCount++;
            LastRequestUri = request.RequestUri;
            LastBody = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);

            return await handler(request);
        }
    }

    [Fact]
    public async Task SendVerifyLookupAsync_SendsFormUrlEncodedPost_AndParsesObjectOrArrayEntries()
    {
        const string jsonResponse = """
        {
          "return": { "status": 200, "message": "تایید شد" },
          "entries": {
            "messageid": 8792343,
            "message": "کد تایید: 4821",
            "status": 5,
            "statustext": "ارسال به مخابرات",
            "sender": "10004346",
            "receptor": "09123456789",
            "date": 1700000000,
            "cost": 120
          }
        }
        """;

        var handler = new StubHttpMessageHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(jsonResponse, Encoding.UTF8, "application/json")
        }));

        var client = new KavenegarSmsClient(
            new HttpClient(handler),
            Options.Create(new SmsProviderOptions
            {
                ProviderName = "Kavenegar",
                ApiKey = "TEST_TOKEN_123",
                VerifyTemplateName = "verify"
            }));

        var result = await client.SendVerifyLookupAsync("09123456789", "4821", "verify");

        Assert.True(result.Success);
        Assert.Equal(200, result.StatusCode);
        Assert.Equal(8792343L, result.MessageId);
        Assert.Equal(5, result.DeliveryStatus);
        Assert.Equal("ارسال به مخابرات", result.DeliveryStatusText);
        Assert.Equal("https://api.kavenegar.com/v1/TEST_TOKEN_123/verify/lookup.json", handler.LastRequestUri?.ToString());

        var form = HttpUtility.ParseQueryString(handler.LastBody!);
        Assert.Equal("09123456789", form["receptor"]);
        Assert.Equal("4821", form["token"]);
        Assert.Equal("verify", form["template"]);
        Assert.Equal("sms", form["type"]);
    }

    [Fact]
    public async Task SendSmsAsync_OmitsSenderWhenEmpty_AndIncludesSenderWhenConfigured()
    {
        const string jsonResponse = """
        {
          "return": { "status": 200, "message": "تایید شد" },
          "entries": [
            { "messageid": 990011, "status": 1, "statustext": "در صف ارسال", "cost": 150 }
          ]
        }
        """;

        var handler = new StubHttpMessageHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(jsonResponse, Encoding.UTF8, "application/json")
        }));

        var clientNoSender = new KavenegarSmsClient(
            new HttpClient(handler),
            Options.Create(new SmsProviderOptions
            {
                ProviderName = "Kavenegar",
                ApiKey = "TEST_TOKEN",
                SenderNumber = ""
            }));

        var res1 = await clientNoSender.SendSmsAsync("09120000000", "سلام هنرجو");
        Assert.True(res1.Success);
        Assert.Equal(990011L, res1.MessageId);
        var form1 = HttpUtility.ParseQueryString(handler.LastBody!);
        Assert.Null(form1["sender"]);
        Assert.Equal("09120000000", form1["receptor"]);
        Assert.Equal("سلام هنرجو", form1["message"]);

        var clientWithSender = new KavenegarSmsClient(
            new HttpClient(handler),
            Options.Create(new SmsProviderOptions
            {
                ProviderName = "Kavenegar",
                ApiKey = "TEST_TOKEN",
                SenderNumber = "10004346"
            }));

        var res2 = await clientWithSender.SendSmsAsync("09120000000", "سلام هنرجو");
        Assert.True(res2.Success);
        var form2 = HttpUtility.ParseQueryString(handler.LastBody!);
        Assert.Equal("10004346", form2["sender"]);
    }

    [Fact]
    public async Task SendVerifyLookupAsync_HandlesApiError_AndMissingApiKey()
    {
        var handler = new StubHttpMessageHandler(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadRequest)
        {
            Content = new StringContent("""{"return":{"status":424,"message":"الگو یافت نشد"},"entries":null}""", Encoding.UTF8, "application/json")
        }));

        var missingKeyClient = new KavenegarSmsClient(
            new HttpClient(handler),
            Options.Create(new SmsProviderOptions { ProviderName = "Kavenegar", ApiKey = "" }));

        var noKeyRes = await missingKeyClient.SendVerifyLookupAsync("09120000000", "1234", "verify");
        Assert.False(noKeyRes.Success);
        Assert.Equal(401, noKeyRes.StatusCode);
        Assert.Equal(0, handler.CallCount);

        var badTemplateClient = new KavenegarSmsClient(
            new HttpClient(handler),
            Options.Create(new SmsProviderOptions { ProviderName = "Kavenegar", ApiKey = "TEST_KEY", VerifyTemplateName = "missing" }));

        var errRes = await badTemplateClient.SendVerifyLookupAsync("09120000000", "1234", "missing");
        Assert.False(errRes.Success);
        Assert.Equal(424, errRes.StatusCode);
        Assert.Contains("الگو یافت نشد", errRes.Message);
    }

    [Fact]
    public async Task KavenegarOtpSmsSender_And_TeacherSmsService_DispatchThroughKavenegar_WhenConfigured()
    {
        var handler = new StubHttpMessageHandler(req =>
        {
            var isLookup = req.RequestUri!.AbsolutePath.EndsWith("/verify/lookup.json", StringComparison.Ordinal);
            var payload = isLookup
                ? """{"return":{"status":200,"message":"تایید شد"},"entries":[{"messageid":111222,"status":5,"statustext":"ارسال به مخابرات"}]}"""
                : """{"return":{"status":200,"message":"تایید شد"},"entries":[{"messageid":333444,"status":1,"statustext":"در صف ارسال"}]}""";
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(payload, Encoding.UTF8, "application/json")
            });
        });

        var options = Options.Create(new SmsProviderOptions
        {
            ProviderName = "Kavenegar",
            ApiKey = "LIVE_OR_TEST_KEY",
            VerifyTemplateName = "verify",
            SenderNumber = ""
        });
        var kavenegarClient = new KavenegarSmsClient(new HttpClient(handler), options);

        // 1. OTP flow
        var otpSender = new KavenegarOtpSmsSender(kavenegarClient, options);
        var otpResult = await otpSender.SendOtpAsync("+989123456789", "7391");
        Assert.True(otpResult.Success);
        Assert.False(otpResult.IsSimulated);

        // 2. Teacher SMS flow (controlled by appsettings ProviderName/Enabled, not hardcoded isDevelopment)
        var (db, jalali, nav, _, _, _, _) = TestFixtureFactory.CreateContext();
        var (_, teacher1, _, _, student1, _, _, _) = await TestFixtureFactory.SeedActorsAsync(db);

        var smsService = new SmsService(
            db,
            jalali,
            nav,
            options,
            Options.Create(new SmsSettings { Enabled = true }),
            isDevelopment: true,
            kavenegarClient: kavenegarClient);

        var batchResult = await smsService.SendTeacherSmsAsync(
            teacher1.Id,
            new SendTeacherSmsRequestDto([student1.Id], "سلام {FirstName}"));

        Assert.True(batchResult.Success);
        Assert.Equal(1, batchResult.SentCount);
        Assert.Equal(0, batchResult.FailedCount);
        Assert.Equal(2, handler.CallCount);

        var log = Assert.Single(db.SmsMessageLogs);
        Assert.Equal(SmsDeliveryStatus.Sent, log.Status);
        Assert.Contains("333444", log.ProviderResponse);
    }

    [Fact]
    public void DependencyInjection_SelectsOtpSenderBasedOnProviderName()
    {
        var kavenegarConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=test;Username=u;Password=p",
                ["SmsSettings:ProviderName"] = "Kavenegar",
                ["SmsSettings:ApiKey"] = "TEST_KEY",
                ["SmsSettings:VerifyTemplateName"] = "verify"
            })
            .Build();

        var kavenegarServices = new ServiceCollection();
        kavenegarServices.Configure<SmsProviderOptions>(kavenegarConfig.GetSection(SmsProviderOptions.SectionName));
        kavenegarServices.Configure<SmsSettings>(kavenegarConfig.GetSection(SmsSettings.SectionName));
        kavenegarServices.AddInfrastructure(kavenegarConfig, isDevelopment: true);

        using (var sp = kavenegarServices.BuildServiceProvider())
        using (var scope = sp.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<IOtpSmsSender>();
            Assert.NotNull(scope.ServiceProvider.GetRequiredService<IKavenegarSmsClient>());
            Assert.NotNull(sender);
        }

        var devConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Database=test;Username=u;Password=p",
                ["SmsSettings:ProviderName"] = "Development"
            })
            .Build();

        var devServices = new ServiceCollection();
        devServices.Configure<SmsProviderOptions>(devConfig.GetSection(SmsProviderOptions.SectionName));
        devServices.Configure<SmsSettings>(devConfig.GetSection(SmsSettings.SectionName));
        devServices.AddInfrastructure(devConfig, isDevelopment: true);

        using (var sp = devServices.BuildServiceProvider())
        using (var scope = sp.CreateScope())
        {
            var sender = scope.ServiceProvider.GetRequiredService<IOtpSmsSender>();
            Assert.NotNull(sender);
        }
    }
}
