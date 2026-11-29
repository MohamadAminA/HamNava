using HamNavaMusic.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HamNavaMusic.Infrastructure.Persistence;

public class HamNavaDbContext(DbContextOptions<HamNavaDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<OtpVerification> OtpVerifications => Set<OtpVerification>();
    public DbSet<OtpRequestLog> OtpRequestLogs => Set<OtpRequestLog>();
    public DbSet<Instrument> Instruments => Set<Instrument>();
    public DbSet<StudentInstrument> StudentInstruments => Set<StudentInstrument>();
    public DbSet<AvailableClassTime> AvailableClassTimes => Set<AvailableClassTime>();
    public DbSet<StudentClassTimeSelection> StudentClassTimeSelections => Set<StudentClassTimeSelection>();

    public DbSet<AcademySetting> AcademySettings => Set<AcademySetting>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<RoomInstrument> RoomInstruments => Set<RoomInstrument>();
    public DbSet<TeacherInstrument> TeacherInstruments => Set<TeacherInstrument>();
    public DbSet<StudentEnrollment> StudentEnrollments => Set<StudentEnrollment>();
    public DbSet<TeacherAvailability> TeacherAvailabilities => Set<TeacherAvailability>();
    public DbSet<TeacherAvailabilityException> TeacherAvailabilityExceptions => Set<TeacherAvailabilityException>();
    public DbSet<StudentWeeklySchedule> StudentWeeklySchedules => Set<StudentWeeklySchedule>();
    public DbSet<ClassSession> ClassSessions => Set<ClassSession>();
    public DbSet<AttendanceHistory> AttendanceHistories => Set<AttendanceHistory>();
    public DbSet<SchedulingHistory> SchedulingHistories => Set<SchedulingHistory>();
    public DbSet<StudentRequest> StudentRequests => Set<StudentRequest>();
    public DbSet<FinancialTransaction> FinancialTransactions => Set<FinancialTransaction>();
    public DbSet<TeacherPayout> TeacherPayouts => Set<TeacherPayout>();
    public DbSet<UserNotification> UserNotifications => Set<UserNotification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasIndex(u => u.PhoneNumber).IsUnique();
            entity.HasIndex(u => u.ReferralCode).IsUnique();
            entity.HasOne(u => u.ReferredByUser)
                  .WithMany()
                  .HasForeignKey(u => u.ReferredByUserId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<OtpVerification>(entity =>
        {
            entity.HasIndex(o => new { o.PhoneNumber, o.IsUsed, o.ExpiresAt });
        });

        modelBuilder.Entity<OtpRequestLog>(entity =>
        {
            entity.HasIndex(o => new { o.PhoneNumber, o.RequestedAt });
        });

        modelBuilder.Entity<StudentInstrument>(entity =>
        {
            entity.HasIndex(si => new { si.StudentId, si.InstrumentId }).IsUnique();
            entity.HasOne(si => si.Student)
                  .WithMany(u => u.StudentInstruments)
                  .HasForeignKey(si => si.StudentId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(si => si.Instrument)
                  .WithMany(i => i.StudentInstruments)
                  .HasForeignKey(si => si.InstrumentId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AvailableClassTime>(entity =>
        {
            entity.HasOne(a => a.Instrument)
                  .WithMany(i => i.AvailableClassTimes)
                  .HasForeignKey(a => a.InstrumentId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<StudentClassTimeSelection>(entity =>
        {
            entity.HasOne(s => s.Student)
                  .WithMany(u => u.ClassTimeSelections)
                  .HasForeignKey(s => s.StudentId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(s => s.AvailableClassTime)
                  .WithMany(a => a.Selections)
                  .HasForeignKey(s => s.AvailableClassTimeId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Room>(entity =>
        {
            entity.HasIndex(r => r.Code).IsUnique();
        });

        modelBuilder.Entity<RoomInstrument>(entity =>
        {
            entity.HasIndex(ri => new { ri.RoomId, ri.InstrumentId }).IsUnique();
            entity.HasOne(ri => ri.Room)
                  .WithMany(r => r.RoomInstruments)
                  .HasForeignKey(ri => ri.RoomId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(ri => ri.Instrument)
                  .WithMany()
                  .HasForeignKey(ri => ri.InstrumentId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TeacherInstrument>(entity =>
        {
            entity.HasIndex(ti => new { ti.TeacherId, ti.InstrumentId }).IsUnique();
            entity.HasOne(ti => ti.Teacher)
                  .WithMany(u => u.TeacherInstruments)
                  .HasForeignKey(ti => ti.TeacherId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(ti => ti.Instrument)
                  .WithMany()
                  .HasForeignKey(ti => ti.InstrumentId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<StudentEnrollment>(entity =>
        {
            entity.HasIndex(e => new { e.StudentId, e.IsActive });
            entity.HasIndex(e => new { e.TeacherId, e.IsActive });
            entity.HasOne(e => e.Student)
                  .WithMany(u => u.StudentEnrollments)
                  .HasForeignKey(e => e.StudentId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Teacher)
                  .WithMany(u => u.TeacherEnrollments)
                  .HasForeignKey(e => e.TeacherId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.Instrument)
                  .WithMany()
                  .HasForeignKey(e => e.InstrumentId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TeacherAvailability>(entity =>
        {
            entity.HasIndex(a => new { a.TeacherId, a.DayOfWeek, a.IsActive });
            entity.HasOne(a => a.Teacher)
                  .WithMany(u => u.TeacherAvailabilities)
                  .HasForeignKey(a => a.TeacherId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(a => a.Room)
                  .WithMany(r => r.TeacherAvailabilities)
                  .HasForeignKey(a => a.RoomId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<TeacherAvailabilityException>(entity =>
        {
            entity.HasIndex(e => new { e.TeacherId, e.ExceptionDate });
            entity.HasOne(e => e.Teacher)
                  .WithMany(u => u.TeacherAvailabilityExceptions)
                  .HasForeignKey(e => e.TeacherId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(e => e.Room)
                  .WithMany()
                  .HasForeignKey(e => e.RoomId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<ClassSession>(entity =>
        {
            entity.Property(s => s.ConcurrencyStamp).IsConcurrencyToken();
            entity.HasIndex(s => new { s.TeacherId, s.SessionDate, s.StartTime });
            entity.HasIndex(s => new { s.TeacherId, s.SessionDate, s.StartTime })
                  .IsUnique()
                  .HasDatabaseName("UX_ClassSessions_Teacher_ActiveSlot")
                  .HasFilter("\"BookingStatus\" = 2 AND \"AttendanceStatus\" <> 5 AND \"AttendanceStatus\" <> 4");
            entity.HasIndex(s => new { s.StudentId, s.SessionDate, s.StartTime });
            entity.HasIndex(s => new { s.StudentId, s.SessionDate, s.StartTime })
                  .IsUnique()
                  .HasDatabaseName("UX_ClassSessions_Student_ActiveSlot")
                  .HasFilter("\"StudentId\" IS NOT NULL AND \"BookingStatus\" = 2 AND \"AttendanceStatus\" <> 5 AND \"AttendanceStatus\" <> 4");
            entity.HasIndex(s => new { s.RoomId, s.SessionDate, s.StartTime });
            entity.HasIndex(s => new { s.SessionDate, s.AttendanceStatus });

            entity.HasOne(s => s.Teacher)
                  .WithMany(u => u.TeacherSessions)
                  .HasForeignKey(s => s.TeacherId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(s => s.Student)
                  .WithMany(u => u.StudentSessions)
                  .HasForeignKey(s => s.StudentId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(s => s.Enrollment)
                  .WithMany(e => e.ClassSessions)
                  .HasForeignKey(s => s.EnrollmentId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(s => s.Room)
                  .WithMany(r => r.ClassSessions)
                  .HasForeignKey(s => s.RoomId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(s => s.Instrument)
                  .WithMany()
                  .HasForeignKey(s => s.InstrumentId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(s => s.TeacherAvailability)
                  .WithMany()
                  .HasForeignKey(s => s.TeacherAvailabilityId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(s => s.WeeklySchedule)
                  .WithMany(ws => ws.ClassSessions)
                  .HasForeignKey(s => s.WeeklyScheduleId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(s => s.OriginalSession)
                  .WithMany()
                  .HasForeignKey(s => s.OriginalSessionId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(s => s.AttendanceRecordedByUser)
                  .WithMany()
                  .HasForeignKey(s => s.AttendanceRecordedByUserId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<StudentWeeklySchedule>(entity =>
        {
            entity.HasIndex(ws => new { ws.TeacherId, ws.DayOfWeek, ws.IsActive });
            entity.HasIndex(ws => new { ws.StudentId, ws.IsActive });
            entity.HasIndex(ws => new { ws.EnrollmentId, ws.IsActive });

            entity.HasOne(ws => ws.Student)
                  .WithMany()
                  .HasForeignKey(ws => ws.StudentId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(ws => ws.Teacher)
                  .WithMany()
                  .HasForeignKey(ws => ws.TeacherId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(ws => ws.Instrument)
                  .WithMany()
                  .HasForeignKey(ws => ws.InstrumentId)
                  .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(ws => ws.Enrollment)
                  .WithMany()
                  .HasForeignKey(ws => ws.EnrollmentId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(ws => ws.Room)
                  .WithMany()
                  .HasForeignKey(ws => ws.RoomId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(ws => ws.TeacherAvailability)
                  .WithMany()
                  .HasForeignKey(ws => ws.TeacherAvailabilityId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<AttendanceHistory>(entity =>
        {
            entity.HasIndex(h => new { h.ClassSessionId, h.ChangedAt });
            entity.HasOne(h => h.ClassSession)
                  .WithMany(s => s.AttendanceHistories)
                  .HasForeignKey(h => h.ClassSessionId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(h => h.ChangedByUser)
                  .WithMany()
                  .HasForeignKey(h => h.ChangedByUserId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SchedulingHistory>(entity =>
        {
            entity.HasIndex(h => new { h.ClassSessionId, h.CreatedAt });
            entity.HasOne(h => h.ClassSession)
                  .WithMany(s => s.SchedulingHistories)
                  .HasForeignKey(h => h.ClassSessionId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(h => h.ChangedByUser)
                  .WithMany()
                  .HasForeignKey(h => h.ChangedByUserId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<StudentRequest>(entity =>
        {
            entity.HasIndex(r => new { r.StudentId, r.Status });
            entity.HasIndex(r => new { r.TeacherId, r.Status });
            entity.HasOne(r => r.Student)
                  .WithMany()
                  .HasForeignKey(r => r.StudentId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(r => r.Teacher)
                  .WithMany()
                  .HasForeignKey(r => r.TeacherId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(r => r.ProposedTeacher)
                  .WithMany()
                  .HasForeignKey(r => r.ProposedTeacherId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(r => r.ClassSession)
                  .WithMany(s => s.StudentRequests)
                  .HasForeignKey(r => r.ClassSessionId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(r => r.ProposedRoom)
                  .WithMany()
                  .HasForeignKey(r => r.ProposedRoomId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(r => r.ReviewedByUser)
                  .WithMany()
                  .HasForeignKey(r => r.ReviewedByUserId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<FinancialTransaction>(entity =>
        {
            entity.HasIndex(f => new { f.ClassSessionId, f.CreatedAt });
            entity.HasIndex(f => new { f.RecipientUserId, f.CreatedAt });
            entity.HasOne(f => f.ClassSession)
                  .WithMany(s => s.FinancialTransactions)
                  .HasForeignKey(f => f.ClassSessionId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(f => f.RecipientUser)
                  .WithMany()
                  .HasForeignKey(f => f.RecipientUserId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TeacherPayout>(entity =>
        {
            entity.HasIndex(p => new { p.TeacherId, p.PaidAt });
            entity.HasOne(p => p.Teacher)
                  .WithMany()
                  .HasForeignKey(p => p.TeacherId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(p => p.PaidByUser)
                  .WithMany()
                  .HasForeignKey(p => p.PaidByUserId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<UserNotification>(entity =>
        {
            entity.HasIndex(n => new { n.UserId, n.IsRead, n.CreatedAt });
            entity.HasOne(n => n.User)
                  .WithMany(u => u.Notifications)
                  .HasForeignKey(n => n.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.HasIndex(a => new { a.EntityName, a.CreatedAt });
            entity.HasIndex(a => a.UserId);
        });

        SeedData(modelBuilder);
    }

    private static void SeedData(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Instrument>().HasData(
            new Instrument { Id = 1, Name = "ویولن", EnglishName = "Violin", ImagePath = "/assets/media/img/instruments/violin-removebg-preview.png", IsActive = true, SortOrder = 1 },
            new Instrument { Id = 2, Name = "پیانو", EnglishName = "Piano", ImagePath = "/assets/media/img/instruments/piano-removebg-preview.png", IsActive = true, SortOrder = 2 },
            new Instrument { Id = 3, Name = "گیتار باس", EnglishName = "Bass Guitar", ImagePath = "/assets/media/img/instruments/guitar_bass-removebg-preview.png", IsActive = true, SortOrder = 3 },
            new Instrument { Id = 4, Name = "گیتار کلاسیک", EnglishName = "Classical Guitar", ImagePath = "/assets/media/img/instruments/guitar-removebg-preview.png", IsActive = true, SortOrder = 4 },
            new Instrument { Id = 5, Name = "گیتار الکتریک", EnglishName = "Electric Guitar", ImagePath = "/assets/media/img/instruments/electric_guitar-removebg-preview.png", IsActive = true, SortOrder = 5 },
            new Instrument { Id = 6, Name = "ارگ و کیبورد", EnglishName = "Organ and Keyboard", ImagePath = "/assets/media/img/instruments/keyboard-removebg-preview.png", IsActive = true, SortOrder = 6 },
            new Instrument { Id = 7, Name = "سنتور", EnglishName = "Santur", ImagePath = null, IsActive = true, SortOrder = 7 },
            new Instrument { Id = 8, Name = "تار و سه‌تار", EnglishName = "Tar and Setar", ImagePath = null, IsActive = true, SortOrder = 8 }
        );

        modelBuilder.Entity<AvailableClassTime>().HasData(
            new AvailableClassTime { Id = 1, InstrumentId = null, Title = "نوبت عصر شنبه", DayOfWeekLabel = "شنبه‌ها", StartTime = new TimeSpan(16, 0, 0), EndTime = new TimeSpan(17, 0, 0), Capacity = 5, ReservedCount = 0, IsActive = true },
            new AvailableClassTime { Id = 2, InstrumentId = null, Title = "نوبت عصر دوشنبه", DayOfWeekLabel = "دوشنبه‌ها", StartTime = new TimeSpan(17, 30, 0), EndTime = new TimeSpan(18, 30, 0), Capacity = 4, ReservedCount = 0, IsActive = true },
            new AvailableClassTime { Id = 3, InstrumentId = null, Title = "نوبت صبح چهارشنبه", DayOfWeekLabel = "چهارشنبه‌ها", StartTime = new TimeSpan(10, 30, 0), EndTime = new TimeSpan(11, 30, 0), Capacity = 6, ReservedCount = 0, IsActive = true },
            new AvailableClassTime { Id = 4, InstrumentId = null, Title = "نوبت عصر پنج‌شنبه", DayOfWeekLabel = "پنج‌شنبه‌ها", StartTime = new TimeSpan(15, 0, 0), EndTime = new TimeSpan(16, 0, 0), Capacity = 3, ReservedCount = 0, IsActive = true }
        );

        modelBuilder.Entity<AcademySetting>().HasData(
            new AcademySetting
            {
                Id = 1,
                AbsenceNoticeDeadlineHours = 24,
                DefaultAuthorizedAbsenceQuota = 2,
                DefaultRescheduleQuota = 2,
                DefaultSessionDurationMinutes = 45,
                DefaultSessionFee = 450000m,
                TeacherSharePercent = 60m,
                AcademySharePercent = 40m,
                ReferrerSharePercent = 5m,
                ChargeTeacherOnUnauthorizedAbsence = true,
                PayTeacherOnAuthorizedAbsence = false,
                UpdatedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)
            }
        );

        modelBuilder.Entity<Room>().HasData(
            new Room { Id = 1, Name = "کلاس ۱ (بزرگ)", Code = "CLS-1", Capacity = 1, IsActive = true, Notes = "کلاس بزرگ آموزشگاه" },
            new Room { Id = 2, Name = "کلاس ۳ (کوچیک)", Code = "CLS-3", Capacity = 1, IsActive = true, Notes = "کلاس کوچک آموزشگاه" },
            new Room { Id = 3, Name = "اتاق گیتار ۳", Code = "RM-103", Capacity = 1, IsActive = false, Notes = "غیرفعال" },
            new Room { Id = 4, Name = "اتاق موسیقی سنتی ۴", Code = "RM-104", Capacity = 1, IsActive = false, Notes = "غیرفعال" }
        );

        modelBuilder.Entity<RoomInstrument>().HasData(
            new RoomInstrument { Id = 1, RoomId = 1, InstrumentId = 2 },
            new RoomInstrument { Id = 2, RoomId = 1, InstrumentId = 6 },
            new RoomInstrument { Id = 3, RoomId = 2, InstrumentId = 1 },
            new RoomInstrument { Id = 4, RoomId = 3, InstrumentId = 3 },
            new RoomInstrument { Id = 5, RoomId = 3, InstrumentId = 4 },
            new RoomInstrument { Id = 6, RoomId = 3, InstrumentId = 5 },
            new RoomInstrument { Id = 7, RoomId = 4, InstrumentId = 7 },
            new RoomInstrument { Id = 8, RoomId = 4, InstrumentId = 8 }
        );
    }
}
