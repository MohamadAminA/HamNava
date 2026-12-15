using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Configuration;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Application.ViewModels;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Infrastructure.Persistence;
using HamNavaMusic.Infrastructure.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Options;
using Xunit;

namespace HamNavaMusic.Tests;

public class EmailAndDualAuthTests
{
    private sealed class FakeSmsSender : IOtpSmsSender
    {
        public List<(string Phone, string Code)> Sent { get; } = [];
        public Task<SmsSendResult> SendOtpAsync(string phoneNumber, string otpCode, CancellationToken cancellationToken = default)
        {
            Sent.Add((phoneNumber, otpCode));
            return Task.FromResult(new SmsSendResult(true, true, "OK"));
        }
    }

    private sealed class FakeEmailSender : IOtpEmailSender
    {
        public List<(string Email, string Code)> Sent { get; } = [];
        public Task<EmailSendResult> SendOtpAsync(string email, string otpCode, CancellationToken cancellationToken = default)
        {
            Sent.Add((email, otpCode));
            return Task.FromResult(new EmailSendResult(true, "OK"));
        }
    }

    private static (HamNavaDbContext Db, FakeSmsSender Sms, FakeEmailSender Email, AuthService Auth, AcademyManagementService Management) CreateAuth(
        bool smsEnabled,
        bool emailEnabled,
        bool validateCode = true)
    {
        var options = new DbContextOptionsBuilder<HamNavaDbContext>()
            .UseInMemoryDatabase($"HamNavaAuthTest_{Guid.NewGuid():N}")
            .ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning))
            .Options;
        var db = new HamNavaDbContext(options);
        db.Database.EnsureCreated();

        var jalali = new JalaliDateService();
        var nav = new DashboardNavigationService(db, jalali);
        var availability = new TeacherAvailabilityService(db, jalali, nav);
        var scheduling = new SchedulingService(db, jalali, availability, nav);
        var attendance = new AttendanceService(db, jalali, nav);
        var requests = new StudentRequestService(db, jalali, availability, scheduling, attendance, nav);

        var sms = new FakeSmsSender();
        var email = new FakeEmailSender();
        var auth = new AuthService(
            db,
            sms,
            email,
            Options.Create(new OtpOptions { HmacSecret = "test-secret-key-1234567890", ValidateCode = validateCode }),
            Options.Create(new SmsSettings { Enabled = smsEnabled }),
            Options.Create(new EmailSettings { Enabled = emailEnabled }));
        var management = new AcademyManagementService(db, jalali, scheduling, requests, nav);
        return (db, sms, email, auth, management);
    }

    [Fact]
    public async Task BothEnabled_AutoDetectsPhoneAndEmail_AndSendsOtpToCorrectChannel()
    {
        var (db, sms, email, auth, _) = CreateAuth(smsEnabled: true, emailEnabled: true);
        db.Users.Add(new User
        {
            PhoneNumber = "09121112233",
            Email = "student@example.com",
            FirstName = "مریم",
            LastName = "احمدی",
            Role = UserRole.Student,
            ReferralCode = "HNTEST01",
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var emailReq = await auth.RequestOtpAsync("Student@Example.com");
        Assert.True(emailReq.Success);
        Assert.Equal(OtpChannel.Email, emailReq.Channel);
        Assert.Equal("student@example.com", emailReq.NormalizedTarget);
        Assert.Single(email.Sent);
        Assert.Empty(sms.Sent);

        var emailVerify = await auth.VerifyOtpAsync("STUDENT@example.com", email.Sent[0].Code);
        Assert.True(emailVerify.Success);
        Assert.False(emailVerify.NeedsRegistration);
        Assert.Equal("09121112233", emailVerify.User!.PhoneNumber);

        var phoneReq = await auth.RequestOtpAsync("09121112233");
        Assert.True(phoneReq.Success);
        Assert.Equal(OtpChannel.Sms, phoneReq.Channel);
        Assert.Single(sms.Sent);

        var phoneVerify = await auth.VerifyOtpAsync("09121112233", sms.Sent[0].Code);
        Assert.True(phoneVerify.Success);
        Assert.Equal("student@example.com", phoneVerify.User!.Email);
    }

    [Fact]
    public async Task SingleMethodEnabled_RejectsDisabledChannel()
    {
        var (_, _, _, smsOnlyAuth, _) = CreateAuth(smsEnabled: true, emailEnabled: false);
        var emailAttempt = await smsOnlyAuth.RequestOtpAsync("user@example.com");
        Assert.False(emailAttempt.Success);
        Assert.Equal(OtpErrorKind.MethodDisabled, emailAttempt.ErrorKind);

        var (_, _, _, emailOnlyAuth, _) = CreateAuth(smsEnabled: false, emailEnabled: true);
        var phoneAttempt = await emailOnlyAuth.RequestOtpAsync("09123456789");
        Assert.False(phoneAttempt.Success);
        Assert.Equal(OtpErrorKind.MethodDisabled, phoneAttempt.ErrorKind);
    }

    [Fact]
    public async Task BothDisabled_AcceptsBothPhoneAndEmailWithoutOtp()
    {
        var (db, sms, email, auth, _) = CreateAuth(smsEnabled: false, emailEnabled: false);
        db.Users.Add(new User
        {
            PhoneNumber = "09129998877",
            Email = "direct@example.com",
            FirstName = "علی",
            LastName = "رضایی",
            Role = UserRole.Student,
            ReferralCode = "HNTEST02",
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        var byEmail = await auth.RequestOtpAsync("direct@example.com");
        Assert.True(byEmail.Success);
        Assert.False(byEmail.RequiresOtp);
        Assert.False(byEmail.NeedsRegistration);
        Assert.NotNull(byEmail.User);

        var newPhone = await auth.RequestOtpAsync("09120001122");
        Assert.True(newPhone.Success);
        Assert.False(newPhone.RequiresOtp);
        Assert.True(newPhone.NeedsRegistration);

        Assert.Empty(sms.Sent);
        Assert.Empty(email.Sent);
    }

    [Fact]
    public async Task RegisterViaEmail_RequiresSecondaryPhoneAndSmsOtp_WhenSmsEnabled()
    {
        var (_, sms, email, auth, _) = CreateAuth(smsEnabled: true, emailEnabled: true);

        var req = await auth.RequestOtpAsync("newuser@example.com");
        Assert.True(req.Success);
        var ver = await auth.VerifyOtpAsync("newuser@example.com", email.Sent[0].Code);
        Assert.True(ver.Success);
        Assert.True(ver.NeedsRegistration);

        var regToken = auth.CreateRegistrationToken(OtpChannel.Email, ver.NormalizedTarget);

        var modelWithoutSecOtp = new RegisterViewModel
        {
            FirstName = "سارا",
            LastName = "محمدی",
            PhoneNumber = "09123334455",
            Email = ver.NormalizedTarget
        };

        var failRes = await auth.RegisterStudentAsync(modelWithoutSecOtp, OtpChannel.Email, ver.NormalizedTarget, null);
        Assert.False(failRes.Success);

        var secReq = await auth.RequestSecondaryOtpAsync(regToken, "09123334455", OtpChannel.Sms);
        Assert.True(secReq.Success);
        Assert.Single(sms.Sent);

        var secVer = await auth.VerifySecondaryOtpAsync(regToken, "09123334455", OtpChannel.Sms, sms.Sent[0].Code);
        Assert.True(secVer.Success);
        Assert.False(string.IsNullOrEmpty(secVer.VerificationToken));

        var okRes = await auth.RegisterStudentAsync(modelWithoutSecOtp, OtpChannel.Email, ver.NormalizedTarget, secVer.VerificationToken);
        Assert.True(okRes.Success);
        Assert.Equal("09123334455", okRes.User!.PhoneNumber);
        Assert.Equal("newuser@example.com", okRes.User.Email);
    }

    [Fact]
    public async Task RegisterViaPhone_EmailIsOptional_ButRequiresEmailOtpIfProvided()
    {
        var (_, sms, email, auth, _) = CreateAuth(smsEnabled: true, emailEnabled: true);

        // 1. Without email -> succeeds directly
        var req1 = await auth.RequestOtpAsync("09124445566");
        var ver1 = await auth.VerifyOtpAsync("09124445566", sms.Sent[0].Code);
        var noEmailRes = await auth.RegisterStudentAsync(new RegisterViewModel
        {
            FirstName = "نگار",
            LastName = "کریمی",
            PhoneNumber = ver1.NormalizedTarget,
            Email = null
        }, OtpChannel.Sms, ver1.NormalizedTarget, null);
        Assert.True(noEmailRes.Success);
        Assert.Null(noEmailRes.User!.Email);

        // 2. With email -> requires email OTP
        var req2 = await auth.RequestOtpAsync("09125556677");
        var ver2 = await auth.VerifyOtpAsync("09125556677", sms.Sent[1].Code);
        var regToken2 = auth.CreateRegistrationToken(OtpChannel.Sms, ver2.NormalizedTarget);

        var failWithUnverifiedEmail = await auth.RegisterStudentAsync(new RegisterViewModel
        {
            FirstName = "پویا",
            LastName = "نظری",
            PhoneNumber = ver2.NormalizedTarget,
            Email = "pouya@example.com"
        }, OtpChannel.Sms, ver2.NormalizedTarget, null);
        Assert.False(failWithUnverifiedEmail.Success);

        var secReq = await auth.RequestSecondaryOtpAsync(regToken2, "pouya@example.com", OtpChannel.Email);
        Assert.True(secReq.Success);
        Assert.Single(email.Sent);

        var secVer = await auth.VerifySecondaryOtpAsync(regToken2, "pouya@example.com", OtpChannel.Email, email.Sent[0].Code);
        Assert.True(secVer.Success);

        var okWithVerifiedEmail = await auth.RegisterStudentAsync(new RegisterViewModel
        {
            FirstName = "پویا",
            LastName = "نظری",
            PhoneNumber = ver2.NormalizedTarget,
            Email = "pouya@example.com"
        }, OtpChannel.Sms, ver2.NormalizedTarget, secVer.VerificationToken);
        Assert.True(okWithVerifiedEmail.Success);
        Assert.Equal("pouya@example.com", okWithVerifiedEmail.User!.Email);
    }

    [Fact]
    public async Task DuplicateEmail_IsRejectedOnSecondaryOtpAndProfileUpdate()
    {
        var (db, sms, _, auth, management) = CreateAuth(smsEnabled: true, emailEnabled: true);

        var existing = new User
        {
            PhoneNumber = "09127778899",
            Email = "taken@example.com",
            FirstName = "رها",
            LastName = "صادقی",
            Role = UserRole.Student,
            ReferralCode = "HNTAKEN1",
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        var second = new User
        {
            PhoneNumber = "09128889900",
            Email = null,
            FirstName = "کیان",
            LastName = "مرادی",
            Role = UserRole.Student,
            ReferralCode = "HNTAKEN2",
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        db.Users.AddRange(existing, second);
        await db.SaveChangesAsync();

        // Secondary OTP check rejects duplicate email immediately
        var req = await auth.RequestOtpAsync("09126667788");
        var ver = await auth.VerifyOtpAsync("09126667788", sms.Sent[0].Code);
        var regToken = auth.CreateRegistrationToken(OtpChannel.Sms, ver.NormalizedTarget);
        var dupSec = await auth.RequestSecondaryOtpAsync(regToken, "TAKEN@example.com", OtpChannel.Email);
        Assert.False(dupSec.Success);
        Assert.Equal(OtpErrorKind.DuplicateTarget, dupSec.ErrorKind);

        // Profile update rejects duplicate email
        var updateRes = await management.UpdateUserProfileAsync(
            second.Id, second.FirstName, second.LastName, "Taken@example.com", Gender.Male, null);
        Assert.False(updateRes.Success);
    }

    [Fact]
    public async Task ContactChangeOtp_RequiresValidOtpForPhoneAndEmail_AndUpdatesUser()
    {
        var (db, sms, email, auth, _) = CreateAuth(smsEnabled: true, emailEnabled: true);

        var user = new User
        {
            PhoneNumber = "09121110000",
            Email = "old@example.com",
            FirstName = "آوا",
            LastName = "نوری",
            Role = UserRole.Student,
            ReferralCode = "HNCHG001",
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        var other = new User
        {
            PhoneNumber = "09129990000",
            Email = "other@example.com",
            FirstName = "سهراب",
            LastName = "رادی",
            Role = UserRole.Student,
            ReferralCode = "HNCHG002",
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        };
        db.Users.AddRange(user, other);
        await db.SaveChangesAsync();

        // Rejects unchanged or duplicate phone
        var samePhone = await auth.RequestContactChangeOtpAsync(user.Id, "09121110000", OtpChannel.Sms);
        Assert.False(samePhone.Success);

        var dupPhone = await auth.RequestContactChangeOtpAsync(user.Id, "09129990000", OtpChannel.Sms);
        Assert.False(dupPhone.Success);
        Assert.Equal(OtpErrorKind.DuplicateTarget, dupPhone.ErrorKind);

        // Sends SMS OTP to new phone, rejects wrong code, accepts right code
        var phoneReq = await auth.RequestContactChangeOtpAsync(user.Id, "09123334455", OtpChannel.Sms);
        Assert.True(phoneReq.Success);
        Assert.True(phoneReq.RequiresOtp);
        Assert.Single(sms.Sent);

        var wrongPhoneVerify = await auth.VerifyContactChangeOtpAsync(user.Id, "09123334455", OtpChannel.Sms, "0000");
        Assert.False(wrongPhoneVerify.Success);

        var okPhoneVerify = await auth.VerifyContactChangeOtpAsync(user.Id, "09123334455", OtpChannel.Sms, sms.Sent[0].Code);
        Assert.True(okPhoneVerify.Success);
        Assert.Equal("09123334455", okPhoneVerify.User!.PhoneNumber);

        // Sends Email OTP to new email, rejects duplicate, accepts right code
        var dupEmail = await auth.RequestContactChangeOtpAsync(user.Id, "OTHER@example.com", OtpChannel.Email);
        Assert.False(dupEmail.Success);
        Assert.Equal(OtpErrorKind.DuplicateTarget, dupEmail.ErrorKind);

        var emailReq = await auth.RequestContactChangeOtpAsync(user.Id, "NewMail@example.com", OtpChannel.Email);
        Assert.True(emailReq.Success);
        Assert.True(emailReq.RequiresOtp);
        Assert.Single(email.Sent);

        var okEmailVerify = await auth.VerifyContactChangeOtpAsync(user.Id, "NewMail@example.com", OtpChannel.Email, email.Sent[0].Code);
        Assert.True(okEmailVerify.Success);
        Assert.Equal("newmail@example.com", okEmailVerify.User!.Email);
    }

    [Fact]
    public void OtpEmailTemplate_UsesWhiteBackgroundBlackTextAndHeaderLogo()
    {
        var html = SmtpOtpEmailSender.BuildOtpHtmlBody("4829", hasInlineLogo: true);

        Assert.Contains("background-color:#FFFFFF", html);
        Assert.Contains("color:#000000", html);
        Assert.Contains("cid:hamnava-logo", html);
        Assert.Contains("آموزشگاه هم‌نوا", html);
        Assert.Contains("4829", html);
        Assert.DoesNotContain("#F4E3D3", html);
        Assert.DoesNotContain("#FFFDF9", html);
    }

    [Fact]
    public async Task ValidateCodeFalse_SkipsOtpEvenWhenSmsEnabled_AndStillEnforcesChannelFlags()
    {
        var (db, sms, email, auth, _) = CreateAuth(smsEnabled: true, emailEnabled: false, validateCode: false);
        db.Users.Add(new User
        {
            PhoneNumber = "09127778899",
            FirstName = "پویا",
            LastName = "کریمی",
            Role = UserRole.Student,
            ReferralCode = "HNBYP001",
            IsActive = true,
            CreatedAt = DateTimeOffset.UtcNow,
            UpdatedAt = DateTimeOffset.UtcNow
        });
        await db.SaveChangesAsync();

        // Disabled email channel is still rejected because SmsSettings.Enabled is true
        var emailAttempt = await auth.RequestOtpAsync("user@example.com");
        Assert.False(emailAttempt.Success);
        Assert.Equal(OtpErrorKind.MethodDisabled, emailAttempt.ErrorKind);

        // Existing phone user skips OTP step completely
        var existingLogin = await auth.RequestOtpAsync("09127778899");
        Assert.True(existingLogin.Success);
        Assert.False(existingLogin.RequiresOtp);
        Assert.False(existingLogin.NeedsRegistration);
        Assert.NotNull(existingLogin.User);
        Assert.Empty(sms.Sent);
        Assert.Empty(email.Sent);

        // New phone user skips OTP and proceeds directly to registration
        var newPhone = await auth.RequestOtpAsync("09120009988");
        Assert.True(newPhone.Success);
        Assert.False(newPhone.RequiresOtp);
        Assert.True(newPhone.NeedsRegistration);
        Assert.Empty(sms.Sent);

        // Register succeeds without secondary OTP token even if email is provided
        var regToken = auth.CreateRegistrationToken(OtpChannel.Sms, "09120009988");
        var regRes = await auth.RegisterStudentAsync(
            new RegisterViewModel
            {
                PhoneNumber = "09120009988",
                FirstName = "ندا",
                LastName = "صادقی",
                Email = "neda@example.com"
            },
            OtpChannel.Sms,
            "09120009988",
            secondaryVerificationToken: null);
        Assert.True(regRes.Success, regRes.Message);
    }
}
