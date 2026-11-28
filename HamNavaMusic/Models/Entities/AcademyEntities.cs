using System.ComponentModel.DataAnnotations;

namespace HamNavaMusic.Models.Entities;

public class Instrument
{
    public int Id { get; set; }

    [Required, MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [Required, MaxLength(100)]
    public string EnglishName { get; set; } = string.Empty;

    [MaxLength(300)]
    public string? ImagePath { get; set; }

    public bool IsActive { get; set; } = true;
    public int SortOrder { get; set; }

    public ICollection<StudentInstrument> StudentInstruments { get; set; } = new List<StudentInstrument>();
    public ICollection<AvailableClassTime> AvailableClassTimes { get; set; } = new List<AvailableClassTime>();
}

public class StudentInstrument
{
    public int Id { get; set; }
    public int StudentId { get; set; }
    public User Student { get; set; } = null!;

    public int InstrumentId { get; set; }
    public Instrument Instrument { get; set; } = null!;

    public DateTimeOffset CreatedAt { get; set; }
}

public class AvailableClassTime
{
    public int Id { get; set; }
    public int? InstrumentId { get; set; }
    public Instrument? Instrument { get; set; }

    [Required, MaxLength(150)]
    public string Title { get; set; } = string.Empty;

    [Required, MaxLength(50)]
    public string DayOfWeekLabel { get; set; } = string.Empty;

    public TimeSpan StartTime { get; set; }
    public TimeSpan EndTime { get; set; }
    public int Capacity { get; set; }
    public int ReservedCount { get; set; }
    public bool IsActive { get; set; } = true;

    public ICollection<StudentClassTimeSelection> Selections { get; set; } = new List<StudentClassTimeSelection>();
}

public class StudentClassTimeSelection
{
    public int Id { get; set; }
    public int StudentId { get; set; }
    public User Student { get; set; } = null!;

    public int? AvailableClassTimeId { get; set; }
    public AvailableClassTime? AvailableClassTime { get; set; }

    public ClassTimeSelectionStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
