using HamNavaMusic.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace HamNavaMusic.Data;

public class HamNavaDbContext(DbContextOptions<HamNavaDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<OtpVerification> OtpVerifications => Set<OtpVerification>();
    public DbSet<OtpRequestLog> OtpRequestLogs => Set<OtpRequestLog>();
    public DbSet<Instrument> Instruments => Set<Instrument>();
    public DbSet<StudentInstrument> StudentInstruments => Set<StudentInstrument>();
    public DbSet<AvailableClassTime> AvailableClassTimes => Set<AvailableClassTime>();
    public DbSet<StudentClassTimeSelection> StudentClassTimeSelections => Set<StudentClassTimeSelection>();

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
    }
}
