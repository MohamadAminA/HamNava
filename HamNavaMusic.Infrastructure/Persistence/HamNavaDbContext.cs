using HamNavaMusic.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace HamNavaMusic.Infrastructure.Persistence;

public class HamNavaDbContext(DbContextOptions<HamNavaDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<OtpVerification> OtpVerifications => Set<OtpVerification>();
    public DbSet<OtpRequestLog> OtpRequestLogs => Set<OtpRequestLog>();
    public DbSet<UserLoginLog> UserLoginLogs => Set<UserLoginLog>();
    public DbSet<Instrument> Instruments => Set<Instrument>();
    public DbSet<StudentInstrument> StudentInstruments => Set<StudentInstrument>();
    public DbSet<AvailableClassTime> AvailableClassTimes => Set<AvailableClassTime>();
    public DbSet<StudentClassTimeSelection> StudentClassTimeSelections => Set<StudentClassTimeSelection>();

    public DbSet<AcademySetting> AcademySettings => Set<AcademySetting>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<RoomInstrument> RoomInstruments => Set<RoomInstrument>();
    public DbSet<TeacherInstrument> TeacherInstruments => Set<TeacherInstrument>();
    public DbSet<EnrollmentPlan> EnrollmentPlans => Set<EnrollmentPlan>();
    public DbSet<TeacherPlanPricing> TeacherPlanPricings => Set<TeacherPlanPricing>();
    public DbSet<StudentEnrollment> StudentEnrollments => Set<StudentEnrollment>();
    public DbSet<EnrollmentPayment> EnrollmentPayments => Set<EnrollmentPayment>();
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

    public DbSet<DiscountCode> DiscountCodes => Set<DiscountCode>();
    public DbSet<DiscountRedemption> DiscountRedemptions => Set<DiscountRedemption>();
    public DbSet<PublicSiteSetting> PublicSiteSettings => Set<PublicSiteSetting>();
    public DbSet<PublicContentItem> PublicContentItems => Set<PublicContentItem>();
    public DbSet<ContactMessage> ContactMessages => Set<ContactMessage>();
    public DbSet<EducationalMedia> EducationalMedias => Set<EducationalMedia>();
    public DbSet<RentalInstrument> RentalInstruments => Set<RentalInstrument>();
    public DbSet<RentalInventoryUnit> RentalInventoryUnits => Set<RentalInventoryUnit>();
    public DbSet<InstrumentRental> InstrumentRentals => Set<InstrumentRental>();
    public DbSet<PracticeAssignment> PracticeAssignments => Set<PracticeAssignment>();
    public DbSet<CourseCertificate> CourseCertificates => Set<CourseCertificate>();
    public DbSet<WithdrawalRequest> WithdrawalRequests => Set<WithdrawalRequest>();
    public DbSet<ReferrerPayout> ReferrerPayouts => Set<ReferrerPayout>();
    public DbSet<SmsTemplate> SmsTemplates => Set<SmsTemplate>();
    public DbSet<SmsMessageLog> SmsMessageLogs => Set<SmsMessageLog>();
    public DbSet<ReferralLinkVisit> ReferralLinkVisits => Set<ReferralLinkVisit>();
    public DbSet<TermPaymentOrder> TermPaymentOrders => Set<TermPaymentOrder>();
    public DbSet<StudentWalletTransaction> StudentWalletTransactions => Set<StudentWalletTransaction>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<User>(entity =>
        {
            entity.HasIndex(u => u.PhoneNumber).IsUnique();
            entity.HasIndex(u => u.Email)
                  .IsUnique()
                  .HasFilter("\"Email\" IS NOT NULL");
            entity.HasIndex(u => u.ReferralCode).IsUnique();
            entity.Property(u => u.CustomReferrerFixedAmount).HasColumnType("numeric(18,2)");
            entity.Property(u => u.WalletBalance).HasColumnType("numeric(18,2)");
            entity.HasOne(u => u.ReferredByUser)
                  .WithMany()
                  .HasForeignKey(u => u.ReferredByUserId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<OtpVerification>(entity =>
        {
            entity.HasIndex(o => new { o.Target, o.Channel, o.IsUsed, o.ExpiresAt });
        });

        modelBuilder.Entity<OtpRequestLog>(entity =>
        {
            entity.HasIndex(o => new { o.Target, o.Channel, o.RequestedAt });
        });

        modelBuilder.Entity<UserLoginLog>(entity =>
        {
            entity.Property(l => l.Role).HasConversion<short>();
            entity.HasIndex(l => new { l.Role, l.LoggedInAt });
            entity.HasIndex(l => l.LoggedInAt);
            entity.HasIndex(l => l.UserId);
            entity.HasOne(l => l.User)
                  .WithMany()
                  .HasForeignKey(l => l.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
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

        modelBuilder.Entity<EnrollmentPlan>(entity =>
        {
            entity.HasIndex(p => new { p.IsActive, p.IsDeleted, p.DisplayOrder });
        });

        modelBuilder.Entity<TeacherPlanPricing>(entity =>
        {
            entity.HasIndex(tp => new { tp.TeacherId, tp.EnrollmentPlanId }).IsUnique();
            entity.HasOne(tp => tp.Teacher)
                  .WithMany()
                  .HasForeignKey(tp => tp.TeacherId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(tp => tp.EnrollmentPlan)
                  .WithMany(p => p.TeacherPricings)
                  .HasForeignKey(tp => tp.EnrollmentPlanId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<StudentEnrollment>(entity =>
        {
            entity.HasIndex(e => new { e.StudentId, e.IsActive });
            entity.HasIndex(e => new { e.TeacherId, e.IsActive });
            entity.HasIndex(e => e.EnrollmentPlanId);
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
            entity.HasOne(e => e.EnrollmentPlan)
                  .WithMany(p => p.Enrollments)
                  .HasForeignKey(e => e.EnrollmentPlanId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(e => e.AppliedDiscountCode)
                  .WithMany()
                  .HasForeignKey(e => e.AppliedDiscountCodeId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<EnrollmentPayment>(entity =>
        {
            entity.HasIndex(p => p.InvoiceNumber).IsUnique();
            entity.HasIndex(p => new { p.EnrollmentId, p.PaidAt });
            entity.HasIndex(p => new { p.StudentId, p.PaidAt });
            entity.HasOne(p => p.Enrollment)
                  .WithMany(e => e.Payments)
                  .HasForeignKey(p => p.EnrollmentId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(p => p.Student)
                  .WithMany()
                  .HasForeignKey(p => p.StudentId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(p => p.RecordedByUser)
                  .WithMany()
                  .HasForeignKey(p => p.RecordedByUserId)
                  .OnDelete(DeleteBehavior.SetNull);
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

        modelBuilder.Entity<DiscountCode>(entity =>
        {
            entity.HasIndex(d => d.Code).IsUnique();
            entity.HasIndex(d => new { d.IsActive, d.IsApproved });
            entity.HasIndex(d => d.OwnerTeacherId);
            entity.HasIndex(d => new { d.TargetUserId, d.BirthdayCycleYear })
                  .IsUnique()
                  .HasDatabaseName("UX_DiscountCodes_Birthday_User_Cycle")
                  .HasFilter("\"IsBirthdayGenerated\" = true AND \"TargetUserId\" IS NOT NULL AND \"BirthdayCycleYear\" IS NOT NULL");

            entity.HasOne(d => d.OwnerTeacher)
                  .WithMany()
                  .HasForeignKey(d => d.OwnerTeacherId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(d => d.TargetUser)
                  .WithMany()
                  .HasForeignKey(d => d.TargetUserId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(d => d.CreatedByUser)
                  .WithMany()
                  .HasForeignKey(d => d.CreatedByUserId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<DiscountRedemption>(entity =>
        {
            entity.HasIndex(r => new { r.DiscountCodeId, r.UserId });
            entity.HasIndex(r => r.EnrollmentId).IsUnique();
            entity.HasOne(r => r.DiscountCode)
                  .WithMany(d => d.Redemptions)
                  .HasForeignKey(r => r.DiscountCodeId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(r => r.User)
                  .WithMany()
                  .HasForeignKey(r => r.UserId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(r => r.Enrollment)
                  .WithMany()
                  .HasForeignKey(r => r.EnrollmentId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PublicContentItem>(entity =>
        {
            entity.HasIndex(c => new { c.SectionType, c.IsVisible, c.DisplayOrder });
        });

        modelBuilder.Entity<EducationalMedia>(entity =>
        {
            entity.HasIndex(m => new { m.TeacherId, m.IsVisible, m.CreatedAt });
            entity.HasIndex(m => new { m.StudentId, m.IsVisible });
            entity.HasOne(m => m.Teacher)
                  .WithMany()
                  .HasForeignKey(m => m.TeacherId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(m => m.Student)
                  .WithMany()
                  .HasForeignKey(m => m.StudentId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(m => m.Enrollment)
                  .WithMany()
                  .HasForeignKey(m => m.EnrollmentId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(m => m.Instrument)
                  .WithMany()
                  .HasForeignKey(m => m.InstrumentId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(m => m.ClassSession)
                  .WithMany()
                  .HasForeignKey(m => m.ClassSessionId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<RentalInstrument>(entity =>
        {
            entity.HasIndex(r => r.IsActive);
            entity.HasOne(r => r.Instrument)
                  .WithMany()
                  .HasForeignKey(r => r.InstrumentId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<RentalInventoryUnit>(entity =>
        {
            entity.HasIndex(u => u.SerialNumber).IsUnique();
            entity.HasIndex(u => new { u.RentalInstrumentId, u.AvailabilityStatus });
            entity.HasOne(u => u.RentalInstrument)
                  .WithMany(r => r.Units)
                  .HasForeignKey(u => u.RentalInstrumentId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<InstrumentRental>(entity =>
        {
            entity.HasIndex(r => new { r.StudentId, r.Status });
            entity.HasIndex(r => new { r.TeacherId, r.Status });
            entity.HasIndex(r => r.RentalInventoryUnitId)
                  .IsUnique()
                  .HasDatabaseName("UX_InstrumentRentals_Unit_Active")
                  .HasFilter("\"RentalInventoryUnitId\" IS NOT NULL AND \"Status\" IN (3, 4)");

            entity.HasOne(r => r.RentalInstrument)
                  .WithMany(ri => ri.Rentals)
                  .HasForeignKey(r => r.RentalInstrumentId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(r => r.RentalInventoryUnit)
                  .WithMany(u => u.Rentals)
                  .HasForeignKey(r => r.RentalInventoryUnitId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(r => r.Student)
                  .WithMany()
                  .HasForeignKey(r => r.StudentId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(r => r.Teacher)
                  .WithMany()
                  .HasForeignKey(r => r.TeacherId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(r => r.ReviewedByTeacher)
                  .WithMany()
                  .HasForeignKey(r => r.ReviewedByTeacherId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(r => r.ReviewedByAdmin)
                  .WithMany()
                  .HasForeignKey(r => r.ReviewedByAdminId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<PracticeAssignment>(entity =>
        {
            entity.HasIndex(p => new { p.TeacherId, p.StudentId, p.Status });
            entity.HasIndex(p => new { p.StudentId, p.Status, p.DueDate });
            entity.HasOne(p => p.Teacher)
                  .WithMany()
                  .HasForeignKey(p => p.TeacherId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(p => p.Student)
                  .WithMany()
                  .HasForeignKey(p => p.StudentId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(p => p.Enrollment)
                  .WithMany()
                  .HasForeignKey(p => p.EnrollmentId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(p => p.Instrument)
                  .WithMany()
                  .HasForeignKey(p => p.InstrumentId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(p => p.ClassSession)
                  .WithMany()
                  .HasForeignKey(p => p.ClassSessionId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<CourseCertificate>(entity =>
        {
            entity.HasIndex(c => c.CertificateNumber).IsUnique();
            entity.HasIndex(c => c.VerificationCode).IsUnique();
            entity.HasIndex(c => c.EnrollmentId).IsUnique();
            entity.HasIndex(c => c.StudentId);
            entity.HasOne(c => c.Student)
                  .WithMany()
                  .HasForeignKey(c => c.StudentId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(c => c.Teacher)
                  .WithMany()
                  .HasForeignKey(c => c.TeacherId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(c => c.Instrument)
                  .WithMany()
                  .HasForeignKey(c => c.InstrumentId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(c => c.Enrollment)
                  .WithMany()
                  .HasForeignKey(c => c.EnrollmentId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(c => c.IssuedByUser)
                  .WithMany()
                  .HasForeignKey(c => c.IssuedByUserId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<WithdrawalRequest>(entity =>
        {
            entity.HasIndex(w => new { w.UserId, w.Status, w.CreatedAt });
            entity.HasIndex(w => new { w.UserRole, w.Status });
            entity.HasOne(w => w.User)
                  .WithMany()
                  .HasForeignKey(w => w.UserId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(w => w.ProcessedByUser)
                  .WithMany()
                  .HasForeignKey(w => w.ProcessedByUserId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(w => w.TeacherPayout)
                  .WithMany()
                  .HasForeignKey(w => w.TeacherPayoutId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(w => w.ReferrerPayout)
                  .WithMany()
                  .HasForeignKey(w => w.ReferrerPayoutId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<ReferrerPayout>(entity =>
        {
            entity.HasIndex(p => new { p.ReferrerId, p.PaidAt });
            entity.HasOne(p => p.Referrer)
                  .WithMany()
                  .HasForeignKey(p => p.ReferrerId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(p => p.PaidByUser)
                  .WithMany()
                  .HasForeignKey(p => p.PaidByUserId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<SmsTemplate>(entity =>
        {
            entity.HasIndex(t => new { t.OwnerTeacherId, t.IsActive });
            entity.HasOne(t => t.OwnerTeacher)
                  .WithMany()
                  .HasForeignKey(t => t.OwnerTeacherId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SmsMessageLog>(entity =>
        {
            entity.HasIndex(l => new { l.SenderUserId, l.CreatedAt });
            entity.HasIndex(l => l.BatchId);
            entity.HasOne(l => l.SenderUser)
                  .WithMany()
                  .HasForeignKey(l => l.SenderUserId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(l => l.RecipientUser)
                  .WithMany()
                  .HasForeignKey(l => l.RecipientUserId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(l => l.Template)
                  .WithMany()
                  .HasForeignKey(l => l.TemplateId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<ReferralLinkVisit>(entity =>
        {
            entity.HasIndex(v => new { v.ReferrerUserId, v.VisitorSessionKey });
            entity.HasOne(v => v.ReferrerUser)
                  .WithMany()
                  .HasForeignKey(v => v.ReferrerUserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TermPaymentOrder>(entity =>
        {
            entity.HasIndex(o => o.OrderNumber).IsUnique();
            entity.HasIndex(o => new { o.StudentId, o.Status, o.CreatedAt });
            entity.HasIndex(o => new { o.TeacherId, o.Status, o.CreatedAt });
            entity.HasIndex(o => o.ZarinpalAuthority);

            entity.HasOne(o => o.Student)
                  .WithMany()
                  .HasForeignKey(o => o.StudentId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(o => o.Teacher)
                  .WithMany()
                  .HasForeignKey(o => o.TeacherId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(o => o.Instrument)
                  .WithMany()
                  .HasForeignKey(o => o.InstrumentId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(o => o.EnrollmentPlan)
                  .WithMany()
                  .HasForeignKey(o => o.EnrollmentPlanId)
                  .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(o => o.AppliedDiscountCodeEntity)
                  .WithMany()
                  .HasForeignKey(o => o.AppliedDiscountCodeId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(o => o.ReviewerUser)
                  .WithMany()
                  .HasForeignKey(o => o.ReviewerUserId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(o => o.CreatedEnrollment)
                  .WithMany()
                  .HasForeignKey(o => o.CreatedEnrollmentId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<StudentWalletTransaction>(entity =>
        {
            entity.HasIndex(t => new { t.StudentId, t.CreatedAt });
            entity.HasOne(t => t.Student)
                  .WithMany()
                  .HasForeignKey(t => t.StudentId)
                  .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(t => t.TermPaymentOrder)
                  .WithMany()
                  .HasForeignKey(t => t.TermPaymentOrderId)
                  .OnDelete(DeleteBehavior.SetNull);
            entity.HasOne(t => t.CreatedByUser)
                  .WithMany()
                  .HasForeignKey(t => t.CreatedByUserId)
                  .OnDelete(DeleteBehavior.SetNull);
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

        modelBuilder.Entity<EnrollmentPlan>().HasData(
            new EnrollmentPlan
            {
                Id = 1,
                Name = "جلسه ۲۰ دقیقه‌ای",
                DurationMinutes = 20,
                StandardPricePerSession = 450000m,
                DiscountedPricePerSession = 400000m,
                UpfrontPaymentPeriodMonths = 3,
                Description = "شروع اصولی و منظم برای یادگیری مستمر در طول هفته",
                FeaturesText = "مدت زمان هر جلسه: ۲۰ دقیقه\nقابل انتخاب برای ۱ تا ۳ ماه\nامکان انتخاب استاد دلخواه",
                IsPopular = true,
                PopularBadgeText = "محبوب‌ترین انتخاب",
                DisplayOrder = 1,
                IsActive = true,
                IsDeleted = false,
                CreatedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
                UpdatedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)
            },
            new EnrollmentPlan
            {
                Id = 2,
                Name = "جلسه ۴۰ دقیقه‌ای",
                DurationMinutes = 40,
                StandardPricePerSession = 675000m,
                DiscountedPricePerSession = 600000m,
                UpfrontPaymentPeriodMonths = 3,
                Description = "زمان بیشتر برای تمرین تکنیک، رپرتوار و پیشرفت عمیق‌تر",
                FeaturesText = "مدت زمان هر جلسه: ۴۰ دقیقه\nقابل انتخاب برای ۱ تا ۳ ماه\nامکان انتخاب استاد دلخواه",
                IsPopular = false,
                PopularBadgeText = null,
                DisplayOrder = 2,
                IsActive = true,
                IsDeleted = false,
                CreatedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero),
                UpdatedAt = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)
            }
        );

        modelBuilder.Entity<AcademySetting>().HasData(
            new AcademySetting
            {
                Id = 1,
                AbsenceNoticeDeadlineHours = 24,
                DefaultAuthorizedAbsenceQuota = 2,
                DefaultRescheduleQuota = 2,
                NewStudentFreeSessionsCount = 2,
                DefaultSessionDurationMinutes = 45,
                DefaultSessionFee = 450000m,
                TeacherSharePercent = 60m,
                AcademySharePercent = 40m,
                ReferrerShareType = ReferrerShareType.FixedAmount,
                ReferrerSharePercent = 5m,
                ReferrerShareFixedAmount = 200000m,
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

        var seedDate = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        modelBuilder.Entity<PublicSiteSetting>().HasData(new PublicSiteSetting
        {
            Id = 1,
            UpdatedAt = seedDate
        });

        modelBuilder.Entity<PublicContentItem>().HasData(
            new PublicContentItem { Id = 1, SectionType = PublicContentSectionType.WorldShowcase, Title = "تدریس مدرسین", ImagePath = "/assets/media/img/teachers/teaching-images/aef2b928-9f7c-47fc-bd1b-c4594c9f34a4.png", AltText = "جلسه آموزش پیانو با اساتید آکادمی موسیقی هم نوا", DisplayOrder = 1, IsVisible = true, CreatedAt = seedDate, UpdatedAt = seedDate },
            new PublicContentItem { Id = 2, SectionType = PublicContentSectionType.WorldShowcase, Title = "نوازندگی هنرجویان", ImagePath = "/assets/media/img/students/makan-xylophone.png", AltText = "نوازندگی هنرجویان در آکادمی موسیقی هم نوا", DisplayOrder = 2, IsVisible = true, CreatedAt = seedDate, UpdatedAt = seedDate },
            new PublicContentItem { Id = 3, SectionType = PublicContentSectionType.WorldShowcase, Title = "فضای مجموعه", ImagePath = "/assets/media/img/teachers/teaching-images/94d79c0f-59f3-47d1-85d9-e65fb803d6c7.png", AltText = "کلاس‌ها و فضای تمرین آکادمی موسیقی هم نوا", DisplayOrder = 3, IsVisible = true, CreatedAt = seedDate, UpdatedAt = seedDate },
            new PublicContentItem { Id = 4, SectionType = PublicContentSectionType.WorldShowcase, Title = "رویداد ها و اجراها", ImagePath = "/assets/media/img/teachers/teaching-images/cceca340-a46c-4806-84e2-58ca5a6846f4.png", AltText = "تدریس ویولن و اجراهای هنرجویی در آکادمی موسیقی هم نوا", DisplayOrder = 4, IsVisible = true, CreatedAt = seedDate, UpdatedAt = seedDate },

            new PublicContentItem { Id = 5, SectionType = PublicContentSectionType.HomepageTeacher, Title = "اهورا آرمان‌فر", Subtitle = "مدرس گیتار بیس", ImagePath = "/assets/media/img/teachers/ahoora%20armanfar.jpg", AltText = "اهورا آرمان‌فر", DisplayOrder = 1, IsVisible = true, CreatedAt = seedDate, UpdatedAt = seedDate },
            new PublicContentItem { Id = 6, SectionType = PublicContentSectionType.HomepageTeacher, Title = "امیرعلی ابراهیمی", Subtitle = "مدرس گیتار و گیتار الکتریک", ImagePath = "/assets/media/img/teachers/amir%20ali%20ebrahimi.jpg", AltText = "امیرعلی ابراهیمی", DisplayOrder = 2, IsVisible = true, CreatedAt = seedDate, UpdatedAt = seedDate },
            new PublicContentItem { Id = 7, SectionType = PublicContentSectionType.HomepageTeacher, Title = "محمدامین آقاکبیری", Subtitle = "مدرس بلز، ملودیکا، پیانو، ارگ و کالیمبا", ImagePath = "/assets/media/img/teachers/mohammad%20amin%20aghakabiri.png", AltText = "محمدامین آقاکبیری", DisplayOrder = 3, IsVisible = true, CreatedAt = seedDate, UpdatedAt = seedDate },
            new PublicContentItem { Id = 8, SectionType = PublicContentSectionType.HomepageTeacher, Title = "معین میرزایی", Subtitle = "مدرس گیتار", ImagePath = "/assets/media/img/teachers/moein%20mirzaie.png", AltText = "معین میرزایی", DisplayOrder = 4, IsVisible = true, CreatedAt = seedDate, UpdatedAt = seedDate },
            new PublicContentItem { Id = 9, SectionType = PublicContentSectionType.HomepageTeacher, Title = "مهدی فرزانه", Subtitle = "مدرس ویولن", ImagePath = "/assets/media/img/teachers/mehdi%20farzane.png", AltText = "مهدی فرزانه", DisplayOrder = 5, IsVisible = true, CreatedAt = seedDate, UpdatedAt = seedDate },

            new PublicContentItem { Id = 10, SectionType = PublicContentSectionType.StudentShowcase, Title = "ماکان نصیری خوزانی", BadgeText = "هنرجوی بلز", Subtitle = "۷ ساله، ۱ سال سابقه نوازندگی", ImagePath = "/assets/media/img/students/makan-xylophone.png", AltText = "اجرای بلز توسط ماکان نصیری خوزانی", DisplayOrder = 1, IsVisible = true, CreatedAt = seedDate, UpdatedAt = seedDate },
            new PublicContentItem { Id = 11, SectionType = PublicContentSectionType.StudentShowcase, Title = "کلاس گروهی هم‌نوازی", BadgeText = "کلاس گروهی", Subtitle = "اجرای گروهی گیتار و هم‌نوازی هنرجویان", ImagePath = "/assets/media/img/teachers/teaching-images/94d79c0f-59f3-47d1-85d9-e65fb803d6c7.png", AltText = "کلاس گروهی گیتار در آکادمی موسیقی هم نوا", DisplayOrder = 2, IsVisible = true, CreatedAt = seedDate, UpdatedAt = seedDate },
            new PublicContentItem { Id = 12, SectionType = PublicContentSectionType.StudentShowcase, Title = "سارا کاظمی", BadgeText = "هنرجوی پیانو", Subtitle = "۱۳ ساله، ۲ سال سابقه نوازندگی", ImagePath = "/assets/media/img/teachers/teaching-images/aef2b928-9f7c-47fc-bd1b-c4594c9f34a4.png", VideoPath = "/assets/media/video/teaching-videos/piano.mp4", AltText = "اجرای پیانو در آکادمی موسیقی هم نوا", DisplayOrder = 3, IsVisible = true, CreatedAt = seedDate, UpdatedAt = seedDate },
            new PublicContentItem { Id = 13, SectionType = PublicContentSectionType.StudentShowcase, Title = "آیدا محمدی", BadgeText = "هنرجوی ویولن", Subtitle = "۱۶ ساله، ۲ سال سابقه نوازندگی", ImagePath = "/assets/media/img/teachers/teaching-images/cceca340-a46c-4806-84e2-58ca5a6846f4.png", VideoPath = "/assets/media/video/teaching-videos/violin.mp4", AltText = "اجرای ویولن در آکادمی موسیقی هم نوا", DisplayOrder = 4, IsVisible = true, CreatedAt = seedDate, UpdatedAt = seedDate },

            new PublicContentItem { Id = 14, SectionType = PublicContentSectionType.BlogArticle, Title = "تاثیر موسیقی بر خلاقیت کودکان", Description = "بررسی تاثیر یادگیری موسیقی بر رشد خلاقیت، تخیل و توانایی‌های ذهنی کودکان.", ImagePath = "/assets/media/img/blog/violin%20girlpng.png", AltText = "تاثیر موسیقی بر خلاقیت کودکان", DisplayOrder = 1, IsVisible = true, CreatedAt = seedDate, UpdatedAt = seedDate },
            new PublicContentItem { Id = 15, SectionType = PublicContentSectionType.BlogArticle, Title = "بهترین سن برای شروع موسیقی", Description = "راهنمای انتخاب سن مناسب برای شروع یادگیری ساز و آشنایی با دنیای موسیقی.", ImagePath = "/assets/media/img/blog/theory%20boy.png", AltText = "بهترین سن برای شروع موسیقی", DisplayOrder = 2, IsVisible = true, CreatedAt = seedDate, UpdatedAt = seedDate },
            new PublicContentItem { Id = 16, SectionType = PublicContentSectionType.BlogArticle, Title = "نت‌خوانی را ساده‌تر یاد بگیریم", Description = "آشنایی مقدماتی با نت‌ها، ریتم و اصول خواندن نت‌های موسیقی.", ImagePath = "/assets/media/img/blog/note.png", AltText = "نت‌خوانی را ساده‌تر یاد بگیریم", DisplayOrder = 3, IsVisible = true, CreatedAt = seedDate, UpdatedAt = seedDate },
            new PublicContentItem { Id = 17, SectionType = PublicContentSectionType.BlogArticle, Title = "استعداد یا تمرین و تکرار؟", Description = "بررسی نقش استمرار، برنامه‌ریزی و تمرین اصولی در پیشرفت موسیقی.", ImagePath = "/assets/media/img/blog/piano%20girl.png", AltText = "استعداد یا تمرین و تکرار؟", DisplayOrder = 4, IsVisible = true, CreatedAt = seedDate, UpdatedAt = seedDate },

            new PublicContentItem { Id = 18, SectionType = PublicContentSectionType.GalleryMedia, Title = "کلاس تخصصی پیانو", Category = "فضای آموزشی", Description = "نمای کلاس آموزشی پیانو آکادمی هم نوا", ImagePath = "/assets/media/img/teachers/teaching-images/aef2b928-9f7c-47fc-bd1b-c4594c9f34a4.png", AltText = "کلاس تخصصی پیانو", DisplayOrder = 1, IsVisible = true, CreatedAt = seedDate, UpdatedAt = seedDate },
            new PublicContentItem { Id = 19, SectionType = PublicContentSectionType.GalleryMedia, Title = "اجرای ویولن هنرجویی", Category = "اجرا و تمرین", Description = "تمرین و اجرای قطعات کلاسیک ویولن", ImagePath = "/assets/media/img/teachers/teaching-images/cceca340-a46c-4806-84e2-58ca5a6846f4.png", VideoPath = "/assets/media/video/teaching-videos/violin.mp4", AltText = "اجرای ویولن هنرجویی", DisplayOrder = 2, IsVisible = true, CreatedAt = seedDate, UpdatedAt = seedDate },
            new PublicContentItem { Id = 20, SectionType = PublicContentSectionType.GalleryMedia, Title = "تمرین گروهی گیتار", Category = "هم‌نوازی", Description = "جلسات هم‌نوازی و هارمونی گروهی", ImagePath = "/assets/media/img/teachers/teaching-images/94d79c0f-59f3-47d1-85d9-e65fb803d6c7.png", AltText = "تمرین گروهی گیتار", DisplayOrder = 3, IsVisible = true, CreatedAt = seedDate, UpdatedAt = seedDate }
        );

        modelBuilder.Entity<SmsTemplate>().HasData(
            new SmsTemplate { Id = 1, Title = "یادآوری جلسه کلاس", Category = "برنامه کلاسی", Body = "سلام {StudentName} عزیز، یادآوری می‌شود جلسه کلاس موسیقی شما طبق برنامه برقرار است. آکادمی هم‌نوا", IsActive = true, CreatedAt = seedDate },
            new SmsTemplate { Id = 2, Title = "پیگیری تمرین هفتگی", Category = "دفتر تمرین", Body = "سلام {StudentName} عزیز، لطفاً تمرین‌های ثبت‌شده در دفتر تمرین خود را پیش از جلسه بعدی با دقت مرور و گزارش تمرین را ثبت کنید.", IsActive = true, CreatedAt = seedDate },
            new SmsTemplate { Id = 3, Title = "ارسال ویدیوی آموزشی جدید", Category = "محتوای آموزشی", Body = "سلام {StudentName} عزیز، ویدیو/جزوه آموزشی جدیدی برای شما در پنل هنرجوی هم‌نوا بارگذاری شد.", IsActive = true, CreatedAt = seedDate },
            new SmsTemplate { Id = 4, Title = "تبریک و تشویق پیشرفت", Category = "انگیزشی", Body = "سلام {StudentName} عزیز، از تلاش و پیشرفت شما در تمرین‌های اخیر بسیار خرسندیم. با همین انرژی ادامه دهید!", IsActive = true, CreatedAt = seedDate }
        );
    }
}
