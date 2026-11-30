using HamNavaMusic.Application.Configuration;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Infrastructure.Persistence;
using HamNavaMusic.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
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

        services.AddScoped<IOtpSmsSender>(sp => new DevelopmentOtpSmsSender(
            sp.GetRequiredService<IOptions<SmsProviderOptions>>(),
            isDevelopment,
            contentRootPath));
        services.AddScoped<IAuthService, AuthService>();
        services.AddSingleton<IJalaliDateService, JalaliDateService>();
        services.AddScoped<IDashboardNavigationService, DashboardNavigationService>();
        services.AddScoped<IPricingService, PricingService>();
        services.AddScoped<ITeacherAvailabilityService, TeacherAvailabilityService>();
        services.AddScoped<ISchedulingService, SchedulingService>();
        services.AddScoped<IAttendanceService, AttendanceService>();
        services.AddScoped<IStudentRequestService, StudentRequestService>();
        services.AddScoped<IAcademyManagementService, AcademyManagementService>();
        services.AddScoped<IProfileImageService, ProfileImageService>();
        services.AddScoped<IDiscountService, DiscountService>();
        services.AddScoped<IPublicContentService, PublicContentService>();
        services.AddScoped<IRentalService, RentalService>();
        services.AddScoped<IPracticeNotebookService, PracticeNotebookService>();
        services.AddScoped<IEducationalMediaService, EducationalMediaService>();
        services.AddScoped<IWalletService, WalletService>();
        services.AddScoped<ISmsService>(sp => new SmsService(
            sp.GetRequiredService<HamNavaDbContext>(),
            sp.GetRequiredService<IJalaliDateService>(),
            sp.GetRequiredService<IDashboardNavigationService>(),
            sp.GetRequiredService<IOptions<SmsProviderOptions>>(),
            sp.GetRequiredService<IOptions<SmsSettings>>(),
            isDevelopment,
            contentRootPath));
        services.AddScoped<ICertificateService, CertificateService>();

        return services;
    }
}
