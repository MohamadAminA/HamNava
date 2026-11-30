using System.Data;
using System.Security.Cryptography;
using System.Text;
using HamNavaMusic.Application.Configuration;
using HamNavaMusic.Infrastructure.Persistence;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Application.ViewModels;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
namespace HamNavaMusic.Infrastructure.Services;

public class AuthService(
    HamNavaDbContext db,
    IOtpSmsSender smsSender,
    IOptions<OtpOptions> otpOptions,
    IOptions<SmsSettings> smsSettings) : IAuthService
{
    private readonly HamNavaDbContext _db = db;
    private readonly IOtpSmsSender _smsSender = smsSender;
    private readonly OtpOptions _otp = otpOptions.Value;
    private readonly SmsSettings _smsSettings = smsSettings.Value;

    public async Task<OtpRequestResult> RequestOtpAsync(string rawPhone, CancellationToken ct = default)
    {
        var phone = PhoneNumberNormalizer.Normalize(rawPhone);
        if (!PhoneNumberNormalizer.IsValidIranianMobile(phone))
        {
            return new OtpRequestResult(false, phone, false, 0,
                "شماره موبایل واردشده معتبر نیست. لطفاً یک شماره موبایل ایرانی (مانند 09123456789) وارد کنید.",
                OtpErrorKind.InvalidPhone);
        }

        if (!_smsSettings.Enabled)
        {
            var existingUser = await _db.Users.FirstOrDefaultAsync(u => u.PhoneNumber == phone, ct);
            if (existingUser is not null)
            {
                if (!existingUser.IsActive)
                {
                    return new OtpRequestResult(false, phone, true, 0,
                        "حساب کاربری شما غیرفعال است. لطفاً با پشتیبانی تماس بگیرید.",
                        OtpErrorKind.AccountDisabled,
                        RequiresOtp: false);
                }

                return new OtpRequestResult(true, phone, true, 0,
                    "ورود با موفقیت انجام شد.",
                    RequiresOtp: false,
                    NeedsRegistration: false,
                    User: existingUser);
            }

            return new OtpRequestResult(true, phone, false, 0,
                "شماره موبایل ثبت شد. لطفاً اطلاعات ثبت‌نام خود را تکمیل کنید.",
                RequiresOtp: false,
                NeedsRegistration: true);
        }

        var now = DateTimeOffset.UtcNow;
        var dayStart = new DateTimeOffset(now.UtcDateTime.Date, TimeSpan.Zero);

        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var todaySentLogs = await _db.OtpRequestLogs
            .Where(l => l.PhoneNumber == phone && l.RequestedAt >= dayStart && l.RequestStatus == OtpRequestStatus.Sent)
            .OrderByDescending(l => l.RequestedAt)
            .ToListAsync(ct);

        if (todaySentLogs.Count >= _otp.DailyRequestLimit)
        {
            _db.OtpRequestLogs.Add(new OtpRequestLog
            {
                PhoneNumber = phone,
                RequestedAt = now,
                RequestStatus = OtpRequestStatus.DailyLimitExceeded
            });
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return new OtpRequestResult(false, phone, false, 0,
                "سقف مجاز درخواست کد تأیید روزانه (۱۰ بار) برای این شماره به پایان رسیده است. لطفاً فردا دوباره تلاش کنید.",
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
                    PhoneNumber = phone,
                    RequestedAt = now,
                    RequestStatus = OtpRequestStatus.RateLimited
                });
                await _db.SaveChangesAsync(ct);
                await tx.CommitAsync(ct);

                return new OtpRequestResult(false, phone, false, remaining,
                    $"لطفاً {remaining} ثانیه دیگر برای ارسال مجدد کد تأیید صبر کنید.",
                    OtpErrorKind.RateLimited);
            }
        }

        // Invalidate any previous unused OTPs for this phone number
        var activeOtps = await _db.OtpVerifications
            .Where(o => o.PhoneNumber == phone && !o.IsUsed)
            .ToListAsync(ct);
        foreach (var oldOtp in activeOtps)
        {
            oldOtp.IsUsed = true;
        }

        var otpCode = RandomNumberGenerator.GetInt32(0, 10000).ToString("D4");
        var codeHash = ComputeOtpHash(phone, otpCode);

        _db.OtpVerifications.Add(new OtpVerification
        {
            PhoneNumber = phone,
            CodeHash = codeHash,
            CreatedAt = now,
            ExpiresAt = now.AddMinutes(_otp.ExpirationMinutes),
            FailedAttempts = 0,
            IsUsed = false
        });

        _db.OtpRequestLogs.Add(new OtpRequestLog
        {
            PhoneNumber = phone,
            RequestedAt = now,
            RequestStatus = OtpRequestStatus.Sent
        });

        var isExistingUser = await _db.Users.AnyAsync(u => u.PhoneNumber == phone, ct);

        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        var smsResult = await _smsSender.SendOtpAsync(phone, otpCode, ct);
        if (!smsResult.Success)
        {
            return new OtpRequestResult(false, phone, isExistingUser, 0,
                "خطا در ارسال پیامک کد تأیید. لطفاً کمی بعد دوباره تلاش کنید.",
                OtpErrorKind.ServerError);
        }

        var nextCooldown = todaySentLogs.Count == 0
            ? _otp.FirstResendCooldownSeconds
            : _otp.SubsequentResendCooldownSeconds;

        return new OtpRequestResult(
            true,
            phone,
            isExistingUser,
            nextCooldown,
            "کد تأیید ۴ رقمی به شماره موبایل شما ارسال شد.");
    }

    public async Task<OtpVerifyResult> VerifyOtpAsync(string rawPhone, string rawCode, CancellationToken ct = default)
    {
        var phone = PhoneNumberNormalizer.Normalize(rawPhone);
        if (!_smsSettings.Enabled)
        {
            return new OtpVerifyResult(false, phone, false, null,
                "تأیید پیامکی در حال حاضر غیرفعال است.", OtpErrorKind.ServerError);
        }

        var code = PhoneNumberNormalizer.ToEnglishDigits(rawCode).Trim();

        if (!PhoneNumberNormalizer.IsValidIranianMobile(phone))
        {
            return new OtpVerifyResult(false, phone, false, null,
                "شماره موبایل نامعتبر است.", OtpErrorKind.InvalidPhone);
        }

        if (code.Length != _otp.CodeLength || !code.All(char.IsDigit))
        {
            return new OtpVerifyResult(false, phone, false, null,
                "کد تأیید باید ۴ رقم باشد.", OtpErrorKind.InvalidCode);
        }

        var now = DateTimeOffset.UtcNow;
        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        var latestOtp = await _db.OtpVerifications
            .Where(o => o.PhoneNumber == phone && !o.IsUsed)
            .OrderByDescending(o => o.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (latestOtp is null)
        {
            await tx.CommitAsync(ct);
            return new OtpVerifyResult(false, phone, false, null,
                "کد تأیید فعالی یافت نشد. لطفاً دوباره درخواست کد دهید.", OtpErrorKind.Expired);
        }

        if (latestOtp.ExpiresAt <= now)
        {
            latestOtp.IsUsed = true;
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new OtpVerifyResult(false, phone, false, null,
                "اعتبار کد تأیید به پایان رسیده است. لطفاً کد جدید دریافت کنید.", OtpErrorKind.Expired);
        }

        if (latestOtp.FailedAttempts >= _otp.MaxFailedAttempts)
        {
            latestOtp.IsUsed = true;
            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            return new OtpVerifyResult(false, phone, false, null,
                "تعداد تلاش‌های ناموفق به حداکثر رسید. لطفاً کد تأیید جدید درخواست کنید.", OtpErrorKind.MaxAttemptsReached);
        }

        var expectedHashBytes = Convert.FromHexString(latestOtp.CodeHash);
        var actualHashBytes = Convert.FromHexString(ComputeOtpHash(phone, code));

        if (!CryptographicOperations.FixedTimeEquals(expectedHashBytes, actualHashBytes))
        {
            latestOtp.FailedAttempts++;
            var reachedMax = latestOtp.FailedAttempts >= _otp.MaxFailedAttempts;
            if (reachedMax)
                latestOtp.IsUsed = true;

            await _db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);

            return new OtpVerifyResult(false, phone, false, null,
                reachedMax
                    ? "تعداد تلاش‌های ناموفق به ۱۰ بار رسید و کد باطل شد. لطفاً کد جدید دریافت کنید."
                    : "کد تأیید واردشده نادرست است. لطفاً دوباره بررسی کنید.",
                reachedMax ? OtpErrorKind.MaxAttemptsReached : OtpErrorKind.InvalidCode);
        }

        latestOtp.IsUsed = true;
        latestOtp.VerifiedAt = now;

        var existingUser = await _db.Users.FirstOrDefaultAsync(u => u.PhoneNumber == phone, ct);
        await _db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);

        if (existingUser is not null)
        {
            if (!existingUser.IsActive)
            {
                return new OtpVerifyResult(false, phone, false, null,
                    "حساب کاربری شما غیرفعال است. لطفاً با پشتیبانی تماس بگیرید.",
                    OtpErrorKind.AccountDisabled);
            }

            return new OtpVerifyResult(true, phone, false, existingUser,
                "ورود با موفقیت انجام شد.");
        }

        return new OtpVerifyResult(true, phone, true, null,
            "شماره موبایل تأیید شد. لطفاً اطلاعات ثبت‌نام خود را تکمیل کنید.");
    }

    public async Task<OperationResult> RegisterStudentAsync(RegisterViewModel model, string verifiedPhone, CancellationToken ct = default)
    {
        var phone = PhoneNumberNormalizer.Normalize(verifiedPhone);
        if (!PhoneNumberNormalizer.IsValidIranianMobile(phone))
            return new OperationResult(false, "شماره موبایل تأییدشده معتبر نیست.");

        await using var tx = await _db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);

        if (await _db.Users.AnyAsync(u => u.PhoneNumber == phone, ct))
            return new OperationResult(false, "این شماره موبایل قبلاً ثبت شده است.");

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
                return new OperationResult(false, "فرمت تاریخ تولد جلالی معتبر نیست (مثال: 1380/05/14).");
            birthDate = parsedBirthDate;
        }

        var now = DateTimeOffset.UtcNow;
        var user = new User
        {
            PhoneNumber = phone,
            FirstName = model.FirstName.Trim(),
            LastName = model.LastName.Trim(),
            Email = string.IsNullOrWhiteSpace(model.Email) ? null : model.Email.Trim(),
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

        // Release any previous selection by this student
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

    public string CreateRegistrationToken(string normalizedPhone)
    {
        var exp = DateTimeOffset.UtcNow.AddMinutes(15).ToUnixTimeSeconds();
        var payload = $"{normalizedPhone}|{exp}";
        var sig = ComputeHmacHex($"REG|{payload}");
        return Convert.ToBase64String(Encoding.UTF8.GetBytes($"{payload}|{sig}"));
    }

    public bool ValidateRegistrationToken(string token, out string normalizedPhone)
    {
        normalizedPhone = string.Empty;
        if (string.IsNullOrWhiteSpace(token))
            return false;

        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(token));
            var parts = decoded.Split('|');
            if (parts.Length != 3) return false;

            var phone = parts[0];
            if (!long.TryParse(parts[1], out var exp) || DateTimeOffset.UtcNow.ToUnixTimeSeconds() > exp)
                return false;

            var expectedSig = Convert.FromHexString(ComputeHmacHex($"REG|{phone}|{exp}"));
            var actualSig = Convert.FromHexString(parts[2]);

            if (!CryptographicOperations.FixedTimeEquals(expectedSig, actualSig))
                return false;

            normalizedPhone = phone;
            return PhoneNumberNormalizer.IsValidIranianMobile(phone);
        }
        catch
        {
            return false;
        }
    }

    private string ComputeOtpHash(string phone, string code) => ComputeHmacHex($"OTP|{phone}|{code}");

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
}