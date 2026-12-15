using HamNavaMusic.Application.Configuration;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Infrastructure.Diagnostics;
using HamNavaMusic.Infrastructure.Persistence;
using HamNavaMusic.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace HamNavaMusic.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        bool isDevelopment = false,
        string? contentRootPath = null)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("ConnectionStrings:DefaultConnection is not configured.");

        services.AddDbContext<HamNavaDbContext>(options =>
            options.UseNpgsql(connectionString));

        services.AddSingleton<IKavenegarSmsClient>(sp =>
        {
            var handler = new SocketsHttpHandler
            {
                PooledConnectionLifetime = TimeSpan.FromMinutes(2)
            };
            var httpClient = new HttpClient(handler)
            {
                Timeout = TimeSpan.FromSeconds(15)
            };
            return new KavenegarSmsClient(
                httpClient,
                sp.GetRequiredService<IOptions<SmsProviderOptions>>(),
                sp.GetService<ILogger<KavenegarSmsClient>>());
        });

        AddDiagnosticScopedFactory<IOtpSmsSender>(services, sp =>
        {
            var providerOptions = sp.GetRequiredService<IOptions<SmsProviderOptions>>();
            if (string.Equals(providerOptions.Value.ProviderName, "Kavenegar", StringComparison.OrdinalIgnoreCase))
            {
                return new KavenegarOtpSmsSender(
                    sp.GetRequiredService<IKavenegarSmsClient>(),
                    providerOptions,
                    sp.GetService<ILogger<KavenegarOtpSmsSender>>());
            }

            return new DevelopmentOtpSmsSender(
                providerOptions,
                isDevelopment,
                contentRootPath,
                sp.GetService<ILogger<DevelopmentOtpSmsSender>>());
        });
        AddDiagnosticScopedFactory<IOtpEmailSender>(services, sp => new SmtpOtpEmailSender(
            sp.GetRequiredService<IOptions<EmailSettings>>(),
            sp.GetService<ILogger<SmtpOtpEmailSender>>(),
            contentRootPath));
        AddDiagnosticScoped<IAuthService, AuthService>(services);
        services.AddSingleton<IJalaliDateService, JalaliDateService>();
        AddDiagnosticScoped<IDashboardNavigationService, DashboardNavigationService>(services);
        AddDiagnosticScoped<IPricingService, PricingService>(services);
        AddDiagnosticScoped<ITeacherAvailabilityService, TeacherAvailabilityService>(services);
        AddDiagnosticScoped<ISchedulingService, SchedulingService>(services);
        AddDiagnosticScoped<IAttendanceService, AttendanceService>(services);
        AddDiagnosticScoped<IStudentRequestService, StudentRequestService>(services);
        AddDiagnosticScoped<IAcademyManagementService, AcademyManagementService>(services);
        AddDiagnosticScoped<IAdminReportsService, AdminReportsService>(services);
        AddDiagnosticScoped<IProfileImageService, ProfileImageService>(services);
        AddDiagnosticScoped<IDiscountService, DiscountService>(services);
        AddDiagnosticScoped<IPublicContentService, PublicContentService>(services);
        AddDiagnosticScoped<IRentalService, RentalService>(services);
        AddDiagnosticScoped<IPracticeNotebookService, PracticeNotebookService>(services);
        AddDiagnosticScoped<IWalletService, WalletService>(services);
        AddDiagnosticScopedFactory<ISmsService>(services, sp => new SmsService(
            sp.GetRequiredService<HamNavaDbContext>(),
            sp.GetRequiredService<IJalaliDateService>(),
            sp.GetRequiredService<IDashboardNavigationService>(),
            sp.GetRequiredService<IOptions<SmsProviderOptions>>(),
            sp.GetRequiredService<IOptions<SmsSettings>>(),
            isDevelopment,
            contentRootPath,
            sp.GetService<ILogger<SmsService>>(),
            sp.GetService<IKavenegarSmsClient>()));
        AddDiagnosticScoped<ICertificateService, CertificateService>(services);
        services.AddSingleton<IZarinpalGatewayClient>(sp =>
        {
            var handler = new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(2) };
            var httpClient = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(20) };
            return new ZarinpalGatewayClient(
                httpClient,
                sp.GetRequiredService<IOptions<ZarinpalSettings>>(),
                sp.GetService<ILogger<ZarinpalGatewayClient>>());
        });
        AddDiagnosticScoped<ITermPaymentService, TermPaymentService>(services);

        return services;
    }

    private static void AddDiagnosticScoped<TInterface, TImpl>(IServiceCollection services)
        where TInterface : class
        where TImpl : class, TInterface
    {
        services.AddScoped<TImpl>();
        services.AddScoped<TInterface>(sp => DiagnosticServiceProxy<TInterface>.Create(sp.GetRequiredService<TImpl>()));
    }

    private static void AddDiagnosticScopedFactory<TInterface>(
        IServiceCollection services,
        Func<IServiceProvider, TInterface> factory)
        where TInterface : class
    {
        services.AddScoped<TInterface>(sp => DiagnosticServiceProxy<TInterface>.Create(factory(sp)));
    }
}
