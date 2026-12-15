using System.Data;
using System.Security.Cryptography;
using System.Text;
using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Configuration;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Application.ViewModels;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace HamNavaMusic.Infrastructure.Services;

public class AuthService(
    HamNavaDbContext db,
    IOtpSmsSender smsSender,
    IOtpEmailSender emailSender,
    IOptions<OtpOptions> otpOptions,
    IOptions<SmsSettings> smsSettings,
    IOptions<EmailSettings> emailSettings) : IAuthService
{
    private const string AllowedAdminPhone = "09013348988";
    private readonly HamNavaDbContext _db = db;
    private readonly IOtpSmsSender _smsSender = smsSender;
    private readonly IOtpEmailSender _emailSender = emailSender;
    private readonly OtpOptions _otp = otpOptions.Value;
    private readonly SmsSettings _smsSettings = smsSettings.Value;
    private readonly EmailSettings _emailSettings = emailSettings.Value;

    private bool BothOtpChannelsDisabled => !_smsSettings.Enabled && !_emailSettings.Enabled;
    private bool ShouldSkipOtp => !_otp.ValidateCode || BothOtpChannelsDisabled;

    public async Task<OtpRequestResult> RequestOtpAsync(string rawIdentifier, CancellationToken ct = default)
    {
        if (!TryResolveLoginIdentifier(rawIdentifier, checkEnabledFlags: true,
                out var channel, out var target, out var errorKind, out var errorMessage))
        {
            return new OtpRequestResult(false, target, channel, false, 0, errorMessage, errorKind);
        }

        if (ShouldSkipOtp)
        {
            var existingUser = await FindUserByChannelAsync(channel, target, ct);
            if (existingUser is not null)
            {
                if (!CanUserSignIn(existingUser, out var disabledMessage))
                {
                    return new OtpRequestResult(false, target, channel, true, 0,
                        disabledMessage, OtpErrorKind.AccountDisabled, RequiresOtp: false);
                }

                return new OtpRequestResult(true, target, channel, true, 0,
                    "ورود با موفقیت انجام شد.",
                    RequiresOtp: false,
                    NeedsRegistration: false,
                    User: existingUser);
            }

            var prompt = channel == OtpChannel.Email
                ? "ایمیل ثبت شد. لطفاً اطلاعات ثبت‌نام خود را تکمیل کنید."
                : "شماره موبایل ثبت شد. لطفاً اطلاعات ثبت‌نام خود را تکمیل کنید.";

            return new OtpRequestResult(true, target, channel, false, 0,
                prompt,
                RequiresOtp: false,
                NeedsRegistration: true);
        }

        var isExistingUser = await FindUserByChannelAsync(channel, target, ct) is not null;
        var issueResult = await IssueAndSendOtpAsync(target, channel, ct);
        if (!issueResult.Success)
        {
            return new OtpRequestResult(false, target, channel, isExistingUser,
                issueResult.CooldownSeconds, issueResult.Message, issueResult.ErrorKind);
        }

        return new OtpRequestResult(
            true,
            target,
            channel,
            isExistingUser,
            issueResult.CooldownSeconds,
            issueResult.Message);
    }

    public async Task<OtpVerifyResult> VerifyOtpAsync(string rawIdentifier, string rawCode, CancellationToken ct = default)
    {
        if (!TryResolveLoginIdentifier(rawIdentifier, checkEnabledFlags: true,
                out var channel, out var target, out var errorKind, out var errorMessage))
        {
            return new OtpVerifyResult(false, target, channel, false, null, errorMessage, errorKind);
        }

        if (ShouldSkipOtp)
        {
            return new OtpVerifyResult(false, target, channel, false, null,
                "تأیید کد یک‌بارمصرف در حال حاضر غیرفعال است.", OtpErrorKind.ServerError);
        }

        var verifyResult = await VerifyOtpCoreAsync(target, channel, rawCode, ct);
        if (!verifyResult.Success)
        {
            return new OtpVerifyResult(false, target, channel, false, null,
                verifyResult.Message, verifyResult.ErrorKind);
        }

        var existingUser = await FindUserByChannelAsync(channel, target, ct);
        if (existingUser is not null)
        {
            if (!CanUserSignIn(existingUser, out var disabledMessage))
            {
                return new OtpVerifyResult(false, target, channel, false, null,
                    disabledMessage, OtpErrorKind.AccountDisabled);
            }

            return new OtpVerifyResult(true, target, channel, false, existingUser,
                "ورود با موفقیت انجام شد.");
        }

        var nextMsg = channel == OtpChannel.Email
            ? "ایمیل شما تأیید شد. لطفاً اطلاعات ثبت‌نام خود را تکمیل کنید."
            : "شماره موبایل تأیید شد. لطفاً اطلاعات ثبت‌نام خود را تکمیل کنید.";

        return new OtpVerifyResult(true, target, channel, true, null, nextMsg);
    }

    public async Task<SecondaryOtpRequestResult> RequestSecondaryOtpAsync(
        string registrationToken,
        string rawTarget,
        OtpChannel expectedChannel,
        CancellationToken ct = default)
    {
        if (!ValidateRegistrationToken(registrationToken, out var primaryChannel, out _))
        {
            return new SecondaryOtpRequestResult(false, string.Empty, expectedChannel, 0,
                "نشست ثبت‌نام منقضی شده است. لطفاً دوباره وارد شوید.", OtpErrorKind.Expired);
        }

        if (primaryChannel == expectedChannel)
        {
            return new SecondaryOtpRequestResult(false, string.Empty, expectedChannel, 0,
                "کانال تأیید ثانویه معتبر نیست.", OtpErrorKind.ServerError);
        }

        if (!TryNormalizeAndValidateTarget(rawTarget, expectedChannel,
                out var normalizedTarget, out var invalidKind, out var invalidMessage))
        {
            return new SecondaryOtpRequestResult(false, normalizedTarget, expectedChannel, 0,
                invalidMessage, invalidKind);
        }

        var exists = await FindUserByChannelAsync(expectedChannel, normalizedTarget, ct) is not null;
        if (exists)
        {
            var dupMsg = expectedChannel == OtpChannel.Email
                ? "این ایمیل قبلاً در سیستم ثبت شده است."
                : "این شماره موبایل قبلاً در سیستم ثبت شده است.";
            return new SecondaryOtpRequestResult(false, normalizedTarget, expectedChannel, 0,
                dupMsg, OtpErrorKind.DuplicateTarget);
        }

        if (!ShouldValidateChannelOtp(expectedChannel))
        {
            var token = CreateSecondaryVerificationToken(expectedChannel, normalizedTarget);
            return new SecondaryOtpRequestResult(true, normalizedTarget, expectedChannel, 0,
                "تأیید انجام شد.", RequiresOtp: false, VerificationToken: token);
        }

        var issueResult = await IssueAndSendOtpAsync(normalizedTarget, expectedChannel, ct);
        if (!issueResult.Success)
        {
            return new SecondaryOtpRequestResult(false, normalizedTarget, expectedChannel,
                issueResult.CooldownSeconds, issueResult.Message, issueResult.ErrorKind);
        }

        return new SecondaryOtpRequestResult(true, normalizedTarget, expectedChannel,
            issueResult.CooldownSeconds, issueResult.Message);
    }

    public async Task<SecondaryOtpVerifyResult> VerifySecondaryOtpAsync(
        string registrationToken,
        string rawTarget,
        OtpChannel expectedChannel,
        string rawCode,
        CancellationToken ct = default)
    {
        if (!ValidateRegistrationToken(registrationToken, out var primaryChannel, out _) ||
            primaryChannel == expectedChannel)
        {
            return new SecondaryOtpVerifyResult(false, string.Empty, expectedChannel, null,
                "نشست ثبت‌نام منقضی شده است. لطفاً دوباره وارد شوید.", OtpErrorKind.Expired);
        }

        if (!TryNormalizeAndValidateTarget(rawTarget, expectedChannel,
                out var normalizedTarget, out var invalidKind, out var invalidMessage))
        {
            return new SecondaryOtpVerifyResult(false, normalizedTarget, expectedChannel, null,
                invalidMessage, invalidKind);
        }

        if (!ShouldValidateChannelOtp(expectedChannel))
        {
            var token = CreateSecondaryVerificationToken(expectedChannel, normalizedTarget);
            return new SecondaryOtpVerifyResult(true, normalizedTarget, expectedChannel, token,
                "تأیید انجام شد.");
        }

        var verifyResult = await VerifyOtpCoreAsync(normalizedTarget, expectedChannel, rawCode, ct);
        if (!verifyResult.Success)
        {
            return new SecondaryOtpVerifyResult(false, normalizedTarget, expectedChannel, null,
                verifyResult.Message, verifyResult.ErrorKind);
        }

        var verificationToken = CreateSecondaryVerificationToken(expectedChannel, normalizedTarget);
        var okMsg = expectedChannel == OtpChannel.Email
            ? "ایمیل شما با موفقیت تأیید شد."
            : "شماره موبایل شما با موفقیت تأیید شد.";

        return new SecondaryOtpVerifyResult(true, normalizedTarget, expectedChannel, verificationToken, okMsg);
    }

    public async Task<ContactChangeOtpRequestResult> RequestContactChangeOtpAsync(
        int userId,
        string rawTarget,
        OtpChannel channel,
        CancellationToken ct = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
        {
            return new ContactChangeOtpRequestResult(false, string.Empty, channel, 0,
                "کاربر یافت نشد.", OtpErrorKind.ServerError);
        }

        if (!TryNormalizeAndValidateTarget(rawTarget, channel,
                out var normalizedTarget, out var invalidKind, out var invalidMessage))
        {
            return new ContactChangeOtpRequestResult(false, normalizedTarget, channel, 0,
                invalidMessage, invalidKind);
        }

        var isSameAsCurrent = channel == OtpChannel.Sms
            ? string.Equals(user.PhoneNumber, normalizedTarget, StringComparison.Ordinal)
            : !string.IsNullOrWhiteSpace(user.Email) &&
              string.Equals(AuthIdentifierHelper.NormalizeEmail(user.Email), normalizedTarget, StringComparison.Ordinal);

        if (isSameAsCurrent)
        {
            var sameMsg = channel == OtpChannel.Email
                ? "این ایمیل هم‌اکنون در حساب کاربری شما ثبت شده است."
                : "این شماره موبایل هم‌اکنون در حساب کاربری شما ثبت شده است.";
            return new ContactChangeOtpRequestResult(false, normalizedTarget, channel, 0,
                sameMsg, channel == OtpChannel.Email ? OtpErrorKind.InvalidEmail : OtpErrorKind.InvalidPhone);
        }

        var duplicateExists = channel == OtpChannel.Email
            ? await _db.Users.AnyAsync(u => u.Id != userId && u.Email != null && u.Email.ToLower() == normalizedTarget, ct)
            : await _db.Users.AnyAsync(u => u.Id != userId && u.PhoneNumber == normalizedTarget, ct);

        if (duplicateExists)
        {
            var dupMsg = channel == OtpChannel.Email
                ? "این ایمیل قبلاً برای کاربر دیگری ثبت شده است."
                : "این شماره موبایل قبلاً برای کاربر دیگری ثبت شده است.";
            return new ContactChangeOtpRequestResult(false, normalizedTarget, channel, 0,
                dupMsg, OtpErrorKind.DuplicateTarget);
        }

        if (!ShouldValidateChannelOtp(channel))
        {
            if (channel == OtpChannel.Sms)
                user.PhoneNumber = normalizedTarget;
            else
                user.Email = normalizedTarget;
            user.UpdatedAt = DateTimeOffset.UtcNow;
            await _db.SaveChangesAsync(ct);

            var updatedMsg = channel == OtpChannel.Email
                ? "ایمیل شما با موفقیت به‌روزرسانی شد."
                : "شماره موبایل شما با موفقیت به‌روزرسانی شد.";
            return new ContactChangeOtpRequestResult(true, normalizedTarget, channel, 0,
                updatedMsg, RequiresOtp: false, User: user);
        }

        var issueResult = await IssueAndSendOtpAsync(normalizedTarget, channel, ct);
        if (!issueResult.Success)
        {
            return new ContactChangeOtpRequestResult(false, normalizedTarget, channel,
                issueResult.CooldownSeconds, issueResult.Message, issueResult.ErrorKind);
        }

        return new ContactChangeOtpRequestResult(true, normalizedTarget, channel,
            issueResult.CooldownSeconds, issueResult.Message);
    }

    public async Task<ContactChangeOtpVerifyResult> VerifyContactChangeOtpAsync(
        int userId,
        string rawTarget,
        OtpChannel channel,
        string rawCode,
        CancellationToken ct = default)
    {
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Id == userId, ct);
        if (user is null)
        {
            return new ContactChangeOtpVerifyResult(false, string.Empty, channel, null,
                "کاربر یافت نشد.", OtpErrorKind.ServerError);
        }

        if (!TryNormalizeAndValidateTarget(rawTarget, channel,
                out var normalizedTarget, out var invalidKind, out var invalidMessage))
        {
            return new ContactChangeOtpVerifyResult(false, normalizedTarget, channel, null,
                invalidMessage, invalidKind);
        }

        var duplicateExists = channel == OtpChannel.Email
            ? await _db.Users.AnyAsync(u => u.Id != userId && u.Email != null && u.Email.ToLower() == normalizedTarget, ct)
            : await _db.Users.AnyAsync(u => u.Id != userId && u.PhoneNumber == normalizedTarget, ct);

        if (duplicateExists)
        {
            var dupMsg = channel == OtpChannel.Email
                ? "این ایمیل قبلاً برای کاربر دیگری ثبت شده است."
                : "این شماره موبایل قبلاً برای کاربر دیگری ثبت شده است.";
            return new ContactChangeOtpVerifyResult(false, normalizedTarget, channel, null,
                dupMsg, OtpErrorKind.DuplicateTarget);
        }

        if (ShouldValidateChannelOtp(channel))
        {
            var verifyResult = await VerifyOtpCoreAsync(normalizedTarget, channel, rawCode, ct);
            if (!verifyResult.Success)
            {
                return new ContactChangeOtpVerifyResult(false, normalizedTarget, channel, null,
                    verifyResult.Message, verifyResult.ErrorKind);
            }
        }

        if (channel == OtpChannel.Sms)
            user.PhoneNumber = normalizedTarget;
        else
            user.Email = normalizedTarget;
        user.UpdatedAt = DateTimeOffset.UtcNow;
        await _db.SaveChangesAsync(ct);

        var okMsg = channel == OtpChannel.Email
            ? "ایمیل جدید با موفقیت تأیید و ثبت شد."
            : "شماره موبایل جدید با موفقیت تأیید و ثبت شد.";

        return new ContactChangeOtpVerifyResult(true, normalizedTarget, channel, user, okMsg);
    }

    public async Task<OperationResult> RegisterStudentAsync(
        RegisterViewModel model,
        OtpChannel primaryChannel,
        string verifiedPrimaryTarget,
        string? secondaryVerificationToken,
        CancellationToken ct = default)
    {
        string phone;
        string? email;

        if (primaryChannel == OtpChannel.Sms)
        {
            phone = PhoneNumberNormalizer.Normalize(verifiedPrimaryTarget);
            if (!PhoneNumberNormalizer.IsValidIranianMobile(phone))
                return new OperationResult(false, "شماره موبایل تأییدشده معتبر نیست.");

            if (string.IsNullOrWhiteSpace(model.Email))
            {
                email = null;
            }
            else
            {
                email = AuthIdentifierHelper.NormalizeEmail(model.Email);
                if (!AuthIdentifierHelper.IsValidEmail(email))
                    return new OperationResult(false, "فرمت ایمیل واردشده معتبر نیست.");

                if (ShouldValidateChannelOtp(OtpChannel.Email))
                {
                    if (string.IsNullOrWhiteSpace(secondaryVerificationToken) ||
                        !ValidateSecondaryVerificationToken(secondaryVerificationToken, OtpChannel.Email, out var verifiedEmail) ||
                        !string.Equals(verifiedEmail, email, StringComparison.Ordinal))
                    {
                        return new OperationResult(false, "لطفاً ابتدا ایمیل واردشده را با کد تأیید، تأیید کنید.");
                    }
                }
            }
        }
        else
        {
            email = AuthIdentifierHelper.NormalizeEmail(verifiedPrimaryTarget);
            if (!AuthIdentifierHelper.IsValidEmail(email))
                return new OperationResult(false, "ایمیل تأییدشده معتبر نیست.");

            phone = PhoneNumberNormalizer.Normalize(model.PhoneNumber);
            if (!PhoneNumberNormalizer.IsValidIranianMobile(phone))
                return new OperationResult(false, "لطفاً یک شماره موبایل معتبر ایرانی (مانند 09123456789) وارد کنید.");

            if (ShouldValidateChannelOtp(OtpChannel.Sms))
            {
                if (string.IsNullOrWhiteSpace(secondaryVerificationToken) ||
                    !ValidateSecondaryVerificationToken(secondaryVerificationToken, OtpChannel.Sms, out var verifiedPhone) ||
                    !string.Equals(verifiedPhone, phone, StringComparison.Ordinal))
                {
                    return new OperationResult(false, "لطفاً ابتدا شماره موبایل خود را با کد تأیید، تأیید کنید.");
                }
            }
        }

        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        if (await _db.Users.AnyAsync(u => u.PhoneNumber == phone, ct))
            return new OperationResult(false, "این شماره موبایل قبلاً ثبت شده است.");

        if (email is not null && await _db.Users.AnyAsync(u => u.Email != null && u.Email.ToLower() == email, ct))
            return new OperationResult(false, "این ایمیل قبلاً در سیستم ثبت شده است.");

        int? referredByUserId = null;
        if (!string.IsNullOrWhiteSpace(model.ReferralCode))
        {
            var normalizedCode = model.ReferralCode.Trim().ToUpperInvariant();
            var referrer = await _db.Users
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.ReferralCode == normalizedCode && u.IsActive, ct);

            if (referrer is null)
                return new OperationResult(false, "کد معرف واردشده در سیستم یافت نشد یا معتبر نیست.");

            referredByUserId = referrer.Id;
        }

        if (model.PreferredInstrumentId.HasValue)
        {
            var instrumentExists = await _db.Instruments
                .AnyAsync(i => i.Id == model.PreferredInstrumentId.Value && i.IsActive, ct);
            if (!instrumentExists)
                return new OperationResult(false, "ساز انتخاب‌شده معتبر نیست.");
        }

        DateOnly? birthDate = null;
        if (!string.IsNullOrWhiteSpace(model.BirthDateJalali))
        {
            var jalaliHelper = new JalaliDateService();
            if (!jalaliHelper.TryParseJalali(model.BirthDateJalali, out var parsedBirthDate))
                return new OperationResult(false, "فرمت تاریخ تولد  معتبر نیست (مثال: 1380/05/14).");
            birthDate = parsedBirthDate;
        }

        var now = DateTimeOffset.UtcNow;
        var user = new User
        {
            PhoneNumber = phone,
            FirstName = model.FirstName.Trim(),
            LastName = model.LastName.Trim(),
            Email = email,
            Gender = model.Gender,
            BirthDate = birthDate,
            Role = UserRole.Student,
            IsActive = true,
            ReferralCode = await GenerateUniqueReferralCodeAsync(ct),
            ReferredByUserId = referredByUserId,
            CreatedAt = now,
            UpdatedAt = now
        };

        _db.Users.Add(user);
        await _db.SaveChangesAsync(ct);

        if (model.PreferredInstrumentId.HasValue)
        {
            _db.StudentInstruments.Add(new StudentInstrument
            {
                StudentId = user.Id,
                InstrumentId = model.PreferredInstrumentId.Value,
                CreatedAt = now
            });
            await _db.SaveChangesAsync(ct);
        }

        await tx.CommitAsync(ct);
        return new OperationResult(true, "ثبت‌نام شما با موفقیت انجام شد.", user);
    }

    public async Task<List<InstrumentCardViewModel>> GetActiveInstrumentsAsync(int? selectedUserId = null, CancellationToken ct = default)
    {
        var selectedIds = selectedUserId.HasValue
            ? await _db.StudentInstruments
                .Where(si => si.StudentId == selectedUserId.Value)
                .Select(si => si.InstrumentId)
                .ToListAsync(ct)
            : new List<int>();

        return await _db.Instruments
            .Where(i => i.IsActive)
            .OrderBy(i => i.SortOrder)
            .Select(i => new InstrumentCardViewModel
            {
                Id = i.Id,
                Name = i.Name,
                EnglishName = i.EnglishName,
                ImagePath = i.ImagePath,
                IsSelected = selectedIds.Contains(i.Id)
            })
            .ToListAsync(ct);
    }

    public async Task<OperationResult> SaveStudentInstrumentAsync(int studentId, int? instrumentId, CancellationToken ct = default)
    {
        if (!instrumentId.HasValue)
            return new OperationResult(true, "انتخاب ساز به بعد موکول شد.");

        var exists = await _db.Instruments.AnyAsync(i => i.Id == instrumentId.Value && i.IsActive, ct);
        if (!exists)
            return new OperationResult(false, "ساز انتخاب‌شده معتبر نیست.");

        var existing = await _db.StudentInstruments
            .Where(si => si.StudentId == studentId)
            .ToListAsync(ct);
        _db.StudentInstruments.RemoveRange(existing);

        _db.StudentInstruments.Add(new StudentInstrument
        {
            StudentId = studentId,
            InstrumentId = instrumentId.Value,
            CreatedAt = DateTimeOffset.UtcNow
        });

        await _db.SaveChangesAsync(ct);
        return new OperationResult(true, "ساز مورد نظر با موفقیت ذخیره شد.");
    }

    public async Task<List<ClassTimeSlotViewModel>> GetAvailableClassTimesAsync(int studentId, CancellationToken ct = default)
    {
        var selectedSlotId = await _db.StudentClassTimeSelections
            .Where(s => s.StudentId == studentId && s.Status == ClassTimeSelectionStatus.Selected)
            .OrderByDescending(s => s.CreatedAt)
            .Select(s => s.AvailableClassTimeId)
            .FirstOrDefaultAsync(ct);

        var slots = await _db.AvailableClassTimes
            .Where(a => a.IsActive && a.ReservedCount < a.Capacity)
            .OrderBy(a => a.Id)
            .ToListAsync(ct);

        return slots.Select(s => new ClassTimeSlotViewModel
        {
            Id = s.Id,
            Title = s.Title,
            DayOfWeekLabel = s.DayOfWeekLabel,
            TimeRangeLabel = $"{s.StartTime:hh\\:mm} تا {s.EndTime:hh\\:mm}",
            RemainingCapacity = Math.Max(0, s.Capacity - s.ReservedCount),
            IsAvailable = s.IsActive && s.ReservedCount < s.Capacity,
            IsSelected = selectedSlotId == s.Id
        }).ToList();
    }

    public async Task<OperationResult> SaveStudentClassTimeAsync(int studentId, int? classTimeId, bool skip, CancellationToken ct = default)
    {
        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        if (skip || !classTimeId.HasValue)
        {
            _db.StudentClassTimeSelections.Add(new StudentClassTimeSelection
            {
                StudentId = studentId,
                AvailableClassTimeId = null,
                Status = ClassTimeSelectionStatus.Skipped,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new OperationResult(true, "انتخاب زمان کلاس به بعد موکول شد.");
        }

        var previousSelections = await _db.StudentClassTimeSelections
            .Where(s => s.StudentId == studentId && s.Status == ClassTimeSelectionStatus.Selected)
            .ToListAsync(ct);

        foreach (var prev in previousSelections)
        {
            if (prev.AvailableClassTimeId == classTimeId.Value)
            {
                await tx.CommitAsync(ct);
                return new OperationResult(true, "این زمان کلاس قبلاً برای شما ثبت شده است.");
            }
            if (prev.AvailableClassTimeId.HasValue)
            {
                var oldSlot = await _db.AvailableClassTimes.FindAsync([prev.AvailableClassTimeId.Value], ct);
                if (oldSlot is not null && oldSlot.ReservedCount > 0)
                    oldSlot.ReservedCount--;
            }
            prev.Status = ClassTimeSelectionStatus.Cancelled;
        }

        var slot = await _db.AvailableClassTimes.FirstOrDefaultAsync(a => a.Id == classTimeId.Value, ct);
        if (slot is null || !slot.IsActive || slot.ReservedCount >= slot.Capacity)
        {
            await tx.RollbackAsync(ct);
            return new OperationResult(false, "متأسفانه ظرفیت این زمان کلاس تکمیل شده یا غیرفعال است.");
        }

        slot.ReservedCount++;
        _db.StudentClassTimeSelections.Add(new StudentClassTimeSelection
        {
            StudentId = studentId,
            AvailableClassTimeId = slot.Id,
            Status = ClassTimeSelectionStatus.Selected,
            CreatedAt = DateTimeOffset.UtcNow
        });

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return new OperationResult(true, "زمان کلاس با موفقیت ثبت شد.");
    }

    public string CreateRegistrationToken(OtpChannel channel, string normalizedTarget)
        => CreateSignedTargetToken("REG", channel, normalizedTarget, TimeSpan.FromMinutes(30));

    public bool ValidateRegistrationToken(string token, out OtpChannel channel, out string normalizedTarget)
        => ValidateSignedTargetToken("REG", token, out channel, out normalizedTarget);

    public bool ValidateSecondaryVerificationToken(string token, OtpChannel expectedChannel, out string normalizedTarget)
    {
        if (!ValidateSignedTargetToken("SEC", token, out var channel, out normalizedTarget))
            return false;
        return channel == expectedChannel;
    }

    public async Task<bool> RecordReferralLinkVisitAsync(
        string referralCode,
        string visitorKey,
        string? ipAddress,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(referralCode))
            return false;

        var normalized = referralCode.Trim().ToUpperInvariant();
        var referrer = await _db.Users.AsNoTracking()
            .FirstOrDefaultAsync(u => u.ReferralCode == normalized && u.IsActive, ct);
        if (referrer is null)
            return false;

        var safeKey = string.IsNullOrWhiteSpace(visitorKey) ? Guid.NewGuid().ToString("N") : visitorKey.Trim();
        var alreadyCounted = await _db.ReferralLinkVisits.AnyAsync(
            v => v.ReferrerUserId == referrer.Id && v.VisitorSessionKey == safeKey, ct);

        if (!alreadyCounted)
        {
            _db.ReferralLinkVisits.Add(new ReferralLinkVisit
            {
                ReferrerUserId = referrer.Id,
                VisitorSessionKey = safeKey,
                IpAddress = ipAddress,
                CreatedAt = DateTimeOffset.UtcNow
            });
            await _db.SaveChangesAsync(ct);
        }

        return true;
    }

    private bool ShouldValidateChannelOtp(OtpChannel channel) => _otp.ValidateCode && IsChannelEnabled(channel);

    private bool IsChannelEnabled(OtpChannel channel) => channel switch
    {
        OtpChannel.Sms => _smsSettings.Enabled,
        OtpChannel.Email => _emailSettings.Enabled,
        _ => false
    };

    private bool TryResolveLoginIdentifier(
        string? rawIdentifier,
        bool checkEnabledFlags,
        out OtpChannel channel,
        out string normalizedTarget,
        out OtpErrorKind errorKind,
        out string errorMessage)
    {
        channel = AuthIdentifierHelper.DetectChannel(rawIdentifier);

        if (checkEnabledFlags && !BothOtpChannelsDisabled)
        {
            if (channel == OtpChannel.Email && !_emailSettings.Enabled)
            {
                normalizedTarget = string.Empty;
                errorKind = OtpErrorKind.MethodDisabled;
                errorMessage = "ورود با ایمیل در حال حاضر غیرفعال است. لطفاً شماره موبایل خود را وارد کنید.";
                return false;
            }

            if (channel == OtpChannel.Sms && !_smsSettings.Enabled)
            {
                normalizedTarget = string.Empty;
                errorKind = OtpErrorKind.MethodDisabled;
                errorMessage = "ورود با شماره موبایل در حال حاضر غیرفعال است. لطفاً ایمیل خود را وارد کنید.";
                return false;
            }
        }

        return TryNormalizeAndValidateTarget(rawIdentifier, channel, out normalizedTarget, out errorKind, out errorMessage);
    }

    private static bool TryNormalizeAndValidateTarget(
        string? rawTarget,
        OtpChannel channel,
        out string normalizedTarget,
        out OtpErrorKind errorKind,
        out string errorMessage)
    {
        if (channel == OtpChannel.Email)
        {
            normalizedTarget = AuthIdentifierHelper.NormalizeEmail(rawTarget);
            if (!AuthIdentifierHelper.IsValidEmail(normalizedTarget))
            {
                errorKind = OtpErrorKind.InvalidEmail;
                errorMessage = "ایمیل واردشده معتبر نیست. لطفاً یک ایمیل صحیح (مانند name@example.com) وارد کنید.";
                return false;
            }

            errorKind = OtpErrorKind.None;
            errorMessage = string.Empty;
            return true;
        }

        normalizedTarget = PhoneNumberNormalizer.Normalize(rawTarget);
        if (!PhoneNumberNormalizer.IsValidIranianMobile(normalizedTarget))
        {
            errorKind = OtpErrorKind.InvalidPhone;
            errorMessage = "شماره موبایل واردشده معتبر نیست. لطفاً یک شماره موبایل ایرانی (مانند 09123456789) وارد کنید.";
            return false;
        }

        errorKind = OtpErrorKind.None;
        errorMessage = string.Empty;
        return true;
    }

    private Task<User?> FindUserByChannelAsync(OtpChannel channel, string normalizedTarget, CancellationToken ct)
    {
        return channel == OtpChannel.Email
            ? _db.Users.FirstOrDefaultAsync(u => u.Email != null && u.Email.ToLower() == normalizedTarget, ct)
            : _db.Users.FirstOrDefaultAsync(u => u.PhoneNumber == normalizedTarget, ct);
    }

    private static bool CanUserSignIn(User user, out string message)
    {
        if (user.Role == UserRole.Admin && user.PhoneNumber != AllowedAdminPhone)
        {
            message = "ورود به پنل مدیریت فقط با شماره موبایل مجاز امکان‌پذیر است.";
            return false;
        }

        if (!user.IsActive)
        {
            message = "حساب کاربری شما غیرفعال است. لطفاً با پشتیبانی تماس بگیرید.";
            return false;
        }

        message = string.Empty;
        return true;
    }

    private async Task<(bool Success, int CooldownSeconds, string Message, OtpErrorKind ErrorKind)> IssueAndSendOtpAsync(
        string target,
        OtpChannel channel,
        CancellationToken ct)
    {
        var now = DateTimeOffset.UtcNow;
        var dayStart = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);

        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var todaySentLogs = await _db.OtpRequestLogs
            .Where(l => l.Target == target && l.Channel == channel && l.RequestedAt >= dayStart && l.RequestStatus == OtpRequestStatus.Sent)
            .OrderByDescending(l => l.RequestedAt)
            .ToListAsync(ct);

        if (todaySentLogs.Count >= _otp.DailyRequestLimit)
        {
            _db.OtpRequestLogs.Add(new OtpRequestLog
            {
                Target = target,
                Channel = channel,
                RequestedAt = now,
                RequestStatus = OtpRequestStatus.DailyLimitExceeded
            });
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            var limitTargetLabel = channel == OtpChannel.Email ? "این ایمیل" : "این شماره";
            return (false, 0,
                $"سقف مجاز درخواست کد تأیید روزانه (۱۰ بار) برای {limitTargetLabel} به پایان رسیده است. لطفاً فردا دوباره تلاش کنید.",
                OtpErrorKind.DailyLimitExceeded);
        }

        if (todaySentLogs.Count > 0)
        {
            var lastSent = todaySentLogs[0].RequestedAt;
            var requiredCooldown = todaySentLogs.Count == 1
                ? _otp.FirstResendCooldownSeconds
                : _otp.SubsequentResendCooldownSeconds;

            var elapsed = (int)(now - lastSent).TotalSeconds;
            if (elapsed < requiredCooldown)
            {
                var remaining = requiredCooldown - elapsed;
                _db.OtpRequestLogs.Add(new OtpRequestLog
                {
                    Target = target,
                    Channel = channel,
                    RequestedAt = now,
                    RequestStatus = OtpRequestStatus.RateLimited
                });
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);

                return (false, remaining,
                    $"لطفاً {remaining} ثانیه دیگر برای ارسال مجدد کد تأیید صبر کنید.",
                    OtpErrorKind.RateLimited);
            }
        }

        var activeOtps = await _db.OtpVerifications
            .Where(o => o.Target == target && o.Channel == channel && !o.IsUsed)
            .ToListAsync(ct);
        foreach (var oldOtp in activeOtps)
        {
            oldOtp.IsUsed = true;
        }

        var otpCode = RandomNumberGenerator.GetInt32(0, 10000).ToString("D4");
        var codeHash = ComputeOtpHash(channel, target, otpCode);

        _db.OtpVerifications.Add(new OtpVerification
        {
            Target = target,
            Channel = channel,
            CodeHash = codeHash,
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(_otp.ExpirationMinutes),
            FailedAttempts = 0,
            IsUsed = false
        });

        _db.OtpRequestLogs.Add(new OtpRequestLog
        {
            Target = target,
            Channel = channel,
            RequestedAt = now,
            RequestStatus = OtpRequestStatus.Sent
        });

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        if (channel == OtpChannel.Email)
        {
            var emailResult = await _emailSender.SendOtpAsync(target, otpCode, ct);
            if (!emailResult.Success)
            {
                return (false, 0,
                    "خطا در ارسال ایمیل کد تأیید. لطفاً کمی بعد دوباره تلاش کنید.",
                    OtpErrorKind.ServerError);
            }
        }
        else
        {
            var smsResult = await _smsSender.SendOtpAsync(target, otpCode, ct);
            if (!smsResult.Success)
            {
                return (false, 0,
                    "خطا در ارسال پیامک کد تأیید. لطفاً کمی بعد دوباره تلاش کنید.",
                    OtpErrorKind.ServerError);
            }
        }

        var nextCooldown = todaySentLogs.Count == 0
            ? _otp.FirstResendCooldownSeconds
            : _otp.SubsequentResendCooldownSeconds;

        var sentMessage = channel == OtpChannel.Email
            ? "کد تأیید ۴ رقمی به ایمیل شما ارسال شد."
            : "کد تأیید ۴ رقمی به شماره موبایل شما ارسال شد.";

        return (true, nextCooldown, sentMessage, OtpErrorKind.None);
    }

    private async Task<(bool Success, string Message, OtpErrorKind ErrorKind)> VerifyOtpCoreAsync(
        string target,
        OtpChannel channel,
        string rawCode,
        CancellationToken ct)
    {
        var code = PhoneNumberNormalizer.ToEnglishDigits(rawCode).Trim();
        if (code.Length != _otp.CodeLength || !code.All(char.IsDigit))
        {
            return (false, "کد تأیید باید ۴ رقم باشد.", OtpErrorKind.InvalidCode);
        }

        var now = DateTimeOffset.UtcNow;
        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var latestOtp = await _db.OtpVerifications
            .Where(o => o.Target == target && o.Channel == channel && !o.IsUsed)
            .OrderByDescending(o => o.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (latestOtp is null)
        {
            await tx.CommitAsync(ct);
            return (false, "کد تأیید فعالی یافت نشد. لطفاً دوباره درخواست کد دهید.", OtpErrorKind.Expired);
        }

        if (latestOtp.ExpiresAt <= now)
        {
            latestOtp.IsUsed = true;
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return (false, "اعتبار کد تأیید به پایان رسیده است. لطفاً کد جدید دریافت کنید.", OtpErrorKind.Expired);
        }

        if (latestOtp.FailedAttempts >= _otp.MaxFailedAttempts)
        {
            latestOtp.IsUsed = true;
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return (false, "تعداد تلاش‌های ناموفق به حداکثر رسید. لطفاً کد تأیید جدید درخواست کنید.", OtpErrorKind.MaxAttemptsReached);
        }

        var expectedHashBytes = Convert.FromHexString(latestOtp.CodeHash);
        var actualHashBytes = Convert.FromHexString(ComputeOtpHash(channel, target, code));

        if (!CryptographicOperations.FixedTimeEquals(expectedHashBytes, actualHashBytes))
        {
            latestOtp.FailedAttempts++;
            var reachedMax = latestOtp.FailedAttempts >= _otp.MaxFailedAttempts;
            if (reachedMax)
                latestOtp.IsUsed = true;

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return (false,
                reachedMax
                    ? "تعداد تلاش‌های ناموفق به ۱۰ بار رسید و کد باطل شد. لطفاً کد جدید دریافت کنید."
                    : "کد تأیید واردشده نادرست است. لطفاً دوباره بررسی کنید.",
                reachedMax ? OtpErrorKind.MaxAttemptsReached : OtpErrorKind.InvalidCode);
        }

        latestOtp.IsUsed = true;
        latestOtp.VerifiedAt = now;
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        return (true, "کد تأیید با موفقیت بررسی شد.", OtpErrorKind.None);
    }

    private string CreateSecondaryVerificationToken(OtpChannel channel, string normalizedTarget)
        => CreateSignedTargetToken("SEC", channel, normalizedTarget, TimeSpan.FromMinutes(30));

    private string CreateSignedTargetToken(string purpose, OtpChannel channel, string normalizedTarget, TimeSpan lifetime)
    {
        var exp = DateTimeOffset.UtcNow.Add(lifetime).ToUnixTimeSeconds();
        var payload = $"{(int)channel}|{normalizedTarget}|{exp}";
        var sig = ComputeHmacHex($"{purpose}|{payload}");
        return Convert.ToBase64String(Encoding.UTF8.GetBytes($"{payload}|{sig}"));
    }

    private bool ValidateSignedTargetToken(string purpose, string token, out OtpChannel channel, out string normalizedTarget)
    {
        channel = OtpChannel.Sms;
        normalizedTarget = string.Empty;

        if (string.IsNullOrWhiteSpace(token))
            return false;

        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(token));
            var parts = decoded.Split('|');
            if (parts.Length != 4)
                return false;

            if (!int.TryParse(parts[0], out var channelInt) || !Enum.IsDefined(typeof(OtpChannel), channelInt))
                return false;

            channel = (OtpChannel)channelInt;
            var target = parts[1];

            if (!long.TryParse(parts[2], out var exp) || DateTimeOffset.UtcNow.ToUnixTimeSeconds() > exp)
                return false;

            var expectedSig = Convert.FromHexString(ComputeHmacHex($"{purpose}|{channelInt}|{target}|{exp}"));
            var actualSig = Convert.FromHexString(parts[3]);

            if (!CryptographicOperations.FixedTimeEquals(expectedSig, actualSig))
                return false;

            return TryNormalizeAndValidateTarget(target, channel, out normalizedTarget, out _, out _);
        }
        catch
        {
            return false;
        }
    }

    private string ComputeOtpHash(OtpChannel channel, string target, string code)
        => ComputeHmacHex($"OTP|{(int)channel}|{target}|{code}");

    private string ComputeHmacHex(string data)
    {
        var secret = string.IsNullOrWhiteSpace(_otp.HmacSecret)
            ? throw new InvalidOperationException("OtpOptions:HmacSecret is not configured.")
            : _otp.HmacSecret;

        using var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(secret));
        var bytes = hmac.ComputeHash(Encoding.UTF8.GetBytes(data));
        return Convert.ToHexString(bytes);
    }

    private async Task<string> GenerateUniqueReferralCodeAsync(CancellationToken ct)
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        for (var attempt = 0; attempt < 10; attempt++)
        {
            var chars = new char[6];
            for (var i = 0; i < chars.Length; i++)
                chars[i] = alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)];

            var candidate = $"HN{new string(chars)}";
            if (!await _db.Users.AnyAsync(u => u.ReferralCode == candidate, ct))
                return candidate;
        }
        return $"HN{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
    }

    public async Task RecordUserLoginAsync(int userId, UserRole role, CancellationToken ct = default)
    {
        if (userId <= 0)
            return;

        _db.UserLoginLogs.Add(new UserLoginLog
        {
            UserId = userId,
            Role = role,
            LoggedInAt = DateTimeOffset.UtcNow
        });
        await _db.SaveChangesAsync(ct);
    }
}
