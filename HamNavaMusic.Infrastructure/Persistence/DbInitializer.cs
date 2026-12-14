using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HamNavaMusic.Infrastructure.Persistence;

public static class DbInitializer
{
    public static async Task SeedDemoAcademyDataAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HamNavaDbContext>();
        var jalali = scope.ServiceProvider.GetRequiredService<IJalaliDateService>();

        var now = DateTimeOffset.UtcNow;
        var today = jalali.TodayIran();

        // Ensure core demo accounts exist without ever overwriting or deleting existing rows
        var admin = await EnsureUserAsync(db, "09013348988", "امین", "آقاکبیری", UserRole.Admin, "HNADMIN1", "/assets/media/img/teachers/mohammad%20amin%20aghakabiri.png", null, now);
        var teacher1 = await EnsureUserAsync(db, "09131112233", "مهدی", "فرزانه", UserRole.Teacher, "HNTEACH1", "/assets/media/img/teachers/mehdi%20farzane.png", null, now);
        var teacher2 = await EnsureUserAsync(db, "09132223344", "اهورا", "آرمان‌فر", UserRole.Teacher, "HNTEACH2", "/assets/media/img/teachers/ahoora%20armanfar.jpg", null, now);
        var referrer = await EnsureUserAsync(db, "09133334455", "معین", "میرزایی", UserRole.Referrer, "HNREF001", "/assets/media/img/teachers/moein%20mirzaie.png", null, now);
        var student1 = await EnsureUserAsync(db, "09134445566", "سارا", "محمدی", UserRole.Student, "HNSTU001", null, referrer.Id, now);
        var student2 = await EnsureUserAsync(db, "09135556677", "آرش", "کاظمی", UserRole.Student, "HNSTU002", null, null, now);
        var student3 = await EnsureUserAsync(db, "09136667788", "نازنین", "رضایی", UserRole.Student, "HNSTU003", null, referrer.Id, now);

        await EnsureTeacherInstrumentAsync(db, teacher1.Id, 2, now); // Piano
        await EnsureTeacherInstrumentAsync(db, teacher1.Id, 6, now); // Keyboard
        await EnsureTeacherInstrumentAsync(db, teacher2.Id, 1, now); // Violin
        await EnsureTeacherInstrumentAsync(db, teacher2.Id, 4, now); // Classical Guitar

        // Enrollments
        var enroll1 = await EnsureEnrollmentAsync(db, student1.Id, teacher1.Id, 2, 450000m, now);
        var enroll2 = await EnsureEnrollmentAsync(db, student2.Id, teacher1.Id, 2, 450000m, now);
        var enroll3 = await EnsureEnrollmentAsync(db, student3.Id, teacher2.Id, 1, 480000m, now);

        // Teacher weekly availabilities (only seed if teacher has none yet)
        if (!await db.TeacherAvailabilities.AnyAsync(a => a.TeacherId == teacher1.Id))
        {
            db.TeacherAvailabilities.AddRange(
                new TeacherAvailability
                {
                    TeacherId = teacher1.Id,
                    DayOfWeek = DayOfWeek.Saturday,
                    StartTime = new TimeOnly(14, 0),
                    EndTime = new TimeOnly(18, 0),
                    SessionDurationMinutes = 45,
                    RoomId = 1,
                    IsActive = true,
                    CreatedAt = now,
                    UpdatedAt = now
                },
                new TeacherAvailability
                {
                    TeacherId = teacher1.Id,
                    DayOfWeek = DayOfWeek.Monday,
                    StartTime = new TimeOnly(15, 0),
                    EndTime = new TimeOnly(19, 0),
                    SessionDurationMinutes = 45,
                    RoomId = 1,
                    IsActive = true,
                    CreatedAt = now,
                    UpdatedAt = now
                },
                new TeacherAvailability
                {
                    TeacherId = teacher1.Id,
                    DayOfWeek = DayOfWeek.Wednesday,
                    StartTime = new TimeOnly(10, 0),
                    EndTime = new TimeOnly(13, 0),
                    SessionDurationMinutes = 45,
                    RoomId = 1,
                    IsActive = true,
                    CreatedAt = now,
                    UpdatedAt = now
                }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.TeacherAvailabilities.AnyAsync(a => a.TeacherId == teacher2.Id))
        {
            db.TeacherAvailabilities.AddRange(
                new TeacherAvailability
                {
                    TeacherId = teacher2.Id,
                    DayOfWeek = DayOfWeek.Sunday,
                    StartTime = new TimeOnly(14, 0),
                    EndTime = new TimeOnly(18, 0),
                    SessionDurationMinutes = 45,
                    RoomId = 2,
                    IsActive = true,
                    CreatedAt = now,
                    UpdatedAt = now
                },
                new TeacherAvailability
                {
                    TeacherId = teacher2.Id,
                    DayOfWeek = DayOfWeek.Tuesday,
                    StartTime = new TimeOnly(16, 0),
                    EndTime = new TimeOnly(19, 30),
                    SessionDurationMinutes = 45,
                    RoomId = 2,
                    IsActive = true,
                    CreatedAt = now,
                    UpdatedAt = now
                }
            );
            await db.SaveChangesAsync();
        }

        // Seed realistic sessions if none exist yet
        if (!await db.ClassSessions.AnyAsync())
        {
            var pastDate = today.AddDays(-2);
            var tomorrow = today.AddDays(1);
            var inThreeDays = today.AddDays(3);

            var pastSession = new ClassSession
            {
                TeacherId = teacher1.Id,
                StudentId = student1.Id,
                EnrollmentId = enroll1.Id,
                RoomId = 1,
                InstrumentId = 2,
                SessionDate = pastDate,
                StartTime = new TimeOnly(14, 0),
                EndTime = new TimeOnly(14, 45),
                DurationMinutes = 45,
                SessionType = SessionType.Regular,
                BookingStatus = SessionBookingStatus.Booked,
                AttendanceStatus = AttendanceStatus.Pending,
                SessionFee = enroll1.SessionFee,
                CreatedAt = now,
                UpdatedAt = now
            };

            var todaySession1 = new ClassSession
            {
                TeacherId = teacher1.Id,
                StudentId = student1.Id,
                EnrollmentId = enroll1.Id,
                RoomId = 1,
                InstrumentId = 2,
                SessionDate = today,
                StartTime = new TimeOnly(15, 30),
                EndTime = new TimeOnly(16, 15),
                DurationMinutes = 45,
                SessionType = SessionType.Regular,
                BookingStatus = SessionBookingStatus.Booked,
                AttendanceStatus = AttendanceStatus.Pending,
                SessionFee = enroll1.SessionFee,
                CreatedAt = now,
                UpdatedAt = now
            };

            var todaySession2 = new ClassSession
            {
                TeacherId = teacher1.Id,
                StudentId = student2.Id,
                EnrollmentId = enroll2.Id,
                RoomId = 1,
                InstrumentId = 2,
                SessionDate = today,
                StartTime = new TimeOnly(16, 15),
                EndTime = new TimeOnly(17, 0),
                DurationMinutes = 45,
                SessionType = SessionType.Regular,
                BookingStatus = SessionBookingStatus.Booked,
                AttendanceStatus = AttendanceStatus.Pending,
                SessionFee = enroll2.SessionFee,
                CreatedAt = now,
                UpdatedAt = now
            };

            var openSlot = new ClassSession
            {
                TeacherId = teacher1.Id,
                StudentId = null,
                EnrollmentId = null,
                RoomId = 1,
                InstrumentId = 2,
                SessionDate = tomorrow,
                StartTime = new TimeOnly(17, 0),
                EndTime = new TimeOnly(17, 45),
                DurationMinutes = 45,
                SessionType = SessionType.Regular,
                BookingStatus = SessionBookingStatus.Open,
                AttendanceStatus = AttendanceStatus.Pending,
                SessionFee = enroll1.SessionFee,
                CreatedAt = now,
                UpdatedAt = now
            };

            var futureTeacher2 = new ClassSession
            {
                TeacherId = teacher2.Id,
                StudentId = student3.Id,
                EnrollmentId = enroll3.Id,
                RoomId = 2,
                InstrumentId = 1,
                SessionDate = inThreeDays,
                StartTime = new TimeOnly(14, 0),
                EndTime = new TimeOnly(14, 45),
                DurationMinutes = 45,
                SessionType = SessionType.Regular,
                BookingStatus = SessionBookingStatus.Booked,
                AttendanceStatus = AttendanceStatus.Pending,
                SessionFee = enroll3.SessionFee,
                CreatedAt = now,
                UpdatedAt = now
            };

            db.ClassSessions.AddRange(pastSession, todaySession1, todaySession2, openSlot, futureTeacher2);
            await db.SaveChangesAsync();
        }

        // Welcome notifications if user has none
        await EnsureWelcomeNotificationAsync(db, admin.Id, "خوش آمدید به پنل مدیریت هم‌نوا", "سیستم یکپارچه حضور و غیاب و تقویم  آماده بهره‌برداری است.", "/Admin", now);
        await EnsureWelcomeNotificationAsync(db, teacher1.Id, "برنامه هفتگی و حضور و غیاب", "می‌توانید ساعات آزاد خود را مدیریت کرده و حضور و غیاب جلسات را ثبت کنید.", "/Teacher", now);
        await EnsureWelcomeNotificationAsync(db, student1.Id, "داشبورد هنرجوی هم‌نوا", "امکان مشاهده تقویم کلاس‌ها، انتخاب زمان و ثبت درخواست غیبت موجه فعال است.", "/Student", now);
        await EnsureWelcomeNotificationAsync(db, referrer.Id, "پنل همکار معرف", "گزارش هنرجویان معرفی‌شده و سهم معرف شما در این بخش قابل مشاهده است.", "/Referrer", now);
    }

    public static async Task SeedProductionBaseDataAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<HamNavaDbContext>();
        var now = DateTimeOffset.UtcNow;

        if (!await db.Users.AnyAsync(u => u.Role == UserRole.Admin))
        {
            await EnsureUserAsync(db, "09013348988", "امین", "آقاکبیری", UserRole.Admin, "HNADMIN1", null, null, now);
        }

        if (!await db.AcademySettings.AnyAsync())
        {
            db.AcademySettings.Add(new AcademySetting());
            await db.SaveChangesAsync();
        }
    }

    private static async Task<User> EnsureUserAsync(
        HamNavaDbContext db,
        string phone,
        string firstName,
        string lastName,
        UserRole role,
        string referralCode,
        string? profileImagePath,
        int? referredByUserId,
        DateTimeOffset now)
    {
        var user = await db.Users.FirstOrDefaultAsync(u => u.PhoneNumber == phone);
        if (user is not null)
            return user;

        user = new User
        {
            PhoneNumber = phone,
            FirstName = firstName,
            LastName = lastName,
            Role = role,
            IsActive = true,
            ReferralCode = referralCode,
            ReferredByUserId = referredByUserId,
            ProfileImagePath = profileImagePath,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private static async Task EnsureTeacherInstrumentAsync(HamNavaDbContext db, int teacherId, int instrumentId, DateTimeOffset now)
    {
        if (await db.TeacherInstruments.AnyAsync(t => t.TeacherId == teacherId && t.InstrumentId == instrumentId))
            return;
        db.TeacherInstruments.Add(new TeacherInstrument { TeacherId = teacherId, InstrumentId = instrumentId, CreatedAt = now });
        await db.SaveChangesAsync();
    }

    private static async Task<StudentEnrollment> EnsureEnrollmentAsync(
        HamNavaDbContext db,
        int studentId,
        int teacherId,
        int instrumentId,
        decimal fee,
        DateTimeOffset now)
    {
        var existing = await db.StudentEnrollments.FirstOrDefaultAsync(e => e.StudentId == studentId && e.IsActive);
        if (existing is not null)
            return existing;

        var enrollment = new StudentEnrollment
        {
            StudentId = studentId,
            TeacherId = teacherId,
            InstrumentId = instrumentId,
            EnrollmentPlanId = 1,
            PlanNameSnapshot = "جلسه ۲۰ دقیقه‌ای",
            DurationMinutes = 20,
            PaymentType = EnrollmentPaymentType.Standard,
            PeriodMonths = 1,
            TotalSessions = 8,
            RemainingSessions = 8,
            StandardPricePerSessionSnapshot = fee,
            DiscountedPricePerSessionSnapshot = 400000m,
            SessionFee = fee,
            TotalAmount = fee * 8,
            DiscountAmount = 0m,
            PaidAmount = 0m,
            MaxAuthorizedAbsences = 2,
            UsedAuthorizedAbsences = 0,
            MaxReschedules = 2,
            UsedReschedules = 0,
            IsActive = true,
            CreatedAt = now,
            UpdatedAt = now
        };
        db.StudentEnrollments.Add(enrollment);
        await db.SaveChangesAsync();
        return enrollment;
    }

    private static async Task EnsureWelcomeNotificationAsync(
        HamNavaDbContext db,
        int userId,
        string title,
        string message,
        string url,
        DateTimeOffset now)
    {
        if (await db.UserNotifications.AnyAsync(n => n.UserId == userId))
            return;
        db.UserNotifications.Add(new UserNotification
        {
            UserId = userId,
            Title = title,
            Message = message,
            Category = "System",
            ActionUrl = url,
            IsRead = false,
            CreatedAt = now
        });
        await db.SaveChangesAsync();
    }
}
