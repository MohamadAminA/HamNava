using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace HamNavaMusic.Domain.Entities;

public class AcademySetting
{
    public int Id { get; set; }
    public int AbsenceNoticeDeadlineHours { get; set; } = 24;
    public int DefaultAuthorizedAbsenceQuota { get; set; } = 2;
    public int DefaultRescheduleQuota { get; set; } = 2;
    public int DefaultSessionDurationMinutes { get; set; } = 45;

    [Column(TypeName = "numeric(18,2)")]
    public decimal DefaultSessionFee { get; set; } = 450000m;

    [Column(TypeName = "numeric(5,2)")]
    public decimal TeacherSharePercent { get; set; } = 60m;

    [Column(TypeName = "numeric(5,2)")]
    public decimal AcademySharePercent { get; set; } = 40m;

    [Column(TypeName = "numeric(5,2)")]
    public decimal ReferrerSharePercent { get; set; } = 5m;

    public bool ChargeTeacherOnUnauthorizedAbsence { get; set; } = true;
    public bool PayTeacherOnAuthorizedAbsence { get; set; } = false;
    public DateTimeOffset UpdatedAt { get; set; }
}

public class Room
{
    public int Id { get; set; }

    [Required, MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [Required, MaxLength(30)]
    public string Code { get; set; } = string.Empty;

    public int Capacity { get; set; } = 1;
    public bool IsActive { get; set; } = true;

    [MaxLength(300)]
    public string? Notes { get; set; }

    public ICollection<RoomInstrument> RoomInstruments { get; set; } = new List<RoomInstrument>();
    public ICollection<TeacherAvailability> TeacherAvailabilities { get; set; } = new List<TeacherAvailability>();
    public ICollection<ClassSession> ClassSessions { get; set; } = new List<ClassSession>();
}

public class RoomInstrument
{
    public int Id { get; set; }
    public int RoomId { get; set; }
    public Room Room { get; set; } = null!;

    public int InstrumentId { get; set; }
    public Instrument Instrument { get; set; } = null!;
}

public class TeacherInstrument
{
    public int Id { get; set; }
    public int TeacherId { get; set; }
    public User Teacher { get; set; } = null!;

    public int InstrumentId { get; set; }
    public Instrument Instrument { get; set; } = null!;

    public DateTimeOffset CreatedAt { get; set; }
}

public class StudentEnrollment
{
    public int Id { get; set; }

    public int StudentId { get; set; }
    public User Student { get; set; } = null!;

    public int TeacherId { get; set; }
    public User Teacher { get; set; } = null!;

    public int InstrumentId { get; set; }
    public Instrument Instrument { get; set; } = null!;

    public int TotalSessions { get; set; } = 8;
    public int RemainingSessions { get; set; } = 8;

    [Column(TypeName = "numeric(18,2)")]
    public decimal SessionFee { get; set; } = 450000m;

    public int MaxAuthorizedAbsences { get; set; } = 2;
    public int UsedAuthorizedAbsences { get; set; } = 0;

    public int MaxReschedules { get; set; } = 2;
    public int UsedReschedules { get; set; } = 0;

    public bool IsActive { get; set; } = true;

    [MaxLength(400)]
    public string? Notes { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<ClassSession> ClassSessions { get; set; } = new List<ClassSession>();
}

public class TeacherAvailability
{
    public int Id { get; set; }

    public int TeacherId { get; set; }
    public User Teacher { get; set; } = null!;

    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public int SessionDurationMinutes { get; set; } = 45;

    public int? RoomId { get; set; }
    public Room? Room { get; set; }

    public bool IsActive { get; set; } = true;
    public DateOnly? EffectiveStartDate { get; set; }
    public DateOnly? EffectiveEndDate { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }
}

public class TeacherAvailabilityException
{
    public int Id { get; set; }

    public int TeacherId { get; set; }
    public User Teacher { get; set; } = null!;

    public DateOnly ExceptionDate { get; set; }
    public TimeOnly? StartTime { get; set; }
    public TimeOnly? EndTime { get; set; }

    public AvailabilityExceptionType ExceptionType { get; set; } = AvailabilityExceptionType.Unavailable;

    public int? RoomId { get; set; }
    public Room? Room { get; set; }

    [MaxLength(300)]
    public string? Description { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public class ClassSession
{
    public int Id { get; set; }

    public int TeacherId { get; set; }
    public User Teacher { get; set; } = null!;

    public int? StudentId { get; set; }
    public User? Student { get; set; }

    public int? EnrollmentId { get; set; }
    public StudentEnrollment? Enrollment { get; set; }

    public int? RoomId { get; set; }
    public Room? Room { get; set; }

    public int? InstrumentId { get; set; }
    public Instrument? Instrument { get; set; }

    public int? TeacherAvailabilityId { get; set; }
    public TeacherAvailability? TeacherAvailability { get; set; }

    public int? WeeklyScheduleId { get; set; }
    public StudentWeeklySchedule? WeeklySchedule { get; set; }

    public DateOnly SessionDate { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public int DurationMinutes { get; set; }

    public SessionType SessionType { get; set; } = SessionType.Regular;
    public SessionBookingStatus BookingStatus { get; set; } = SessionBookingStatus.Open;
    public AttendanceStatus AttendanceStatus { get; set; } = AttendanceStatus.Pending;

    public int? OriginalSessionId { get; set; }
    public ClassSession? OriginalSession { get; set; }

    [Column(TypeName = "numeric(18,2)")]
    public decimal SessionFee { get; set; }

    public bool SessionConsumed { get; set; }
    public bool AbsenceQuotaConsumed { get; set; }
    public bool IsFinanciallySettled { get; set; }

    public DateTimeOffset? AttendanceRecordedAt { get; set; }
    public int? AttendanceRecordedByUserId { get; set; }
    public User? AttendanceRecordedByUser { get; set; }
    public DateTimeOffset? AttendanceUpdatedAt { get; set; }

    [MaxLength(500)]
    public string? AttendanceNotes { get; set; }

    public Guid ConcurrencyStamp { get; set; } = Guid.NewGuid();
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<AttendanceHistory> AttendanceHistories { get; set; } = new List<AttendanceHistory>();
    public ICollection<SchedulingHistory> SchedulingHistories { get; set; } = new List<SchedulingHistory>();
    public ICollection<FinancialTransaction> FinancialTransactions { get; set; } = new List<FinancialTransaction>();
    public ICollection<StudentRequest> StudentRequests { get; set; } = new List<StudentRequest>();
}

public class StudentWeeklySchedule
{
    public int Id { get; set; }

    public int StudentId { get; set; }
    public User Student { get; set; } = null!;

    public int TeacherId { get; set; }
    public User Teacher { get; set; } = null!;

    public int InstrumentId { get; set; }
    public Instrument Instrument { get; set; } = null!;

    public int? EnrollmentId { get; set; }
    public StudentEnrollment? Enrollment { get; set; }

    public int? RoomId { get; set; }
    public Room? Room { get; set; }

    public int? TeacherAvailabilityId { get; set; }
    public TeacherAvailability? TeacherAvailability { get; set; }

    public DayOfWeek DayOfWeek { get; set; }
    public TimeOnly StartTime { get; set; }
    public TimeOnly EndTime { get; set; }
    public int DurationMinutes { get; set; }

    public DateOnly StartDate { get; set; }
    public DateOnly? EndDate { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public ICollection<ClassSession> ClassSessions { get; set; } = new List<ClassSession>();
}

public class AttendanceHistory
{
    public int Id { get; set; }

    public int ClassSessionId { get; set; }
    public ClassSession ClassSession { get; set; } = null!;

    public AttendanceStatus PreviousStatus { get; set; }
    public AttendanceStatus NewStatus { get; set; }

    public int ChangedByUserId { get; set; }
    public User ChangedByUser { get; set; } = null!;

    public UserRole ChangedByRole { get; set; }
    public DateTimeOffset ChangedAt { get; set; }

    [MaxLength(500)]
    public string? Reason { get; set; }
}

public class SchedulingHistory
{
    public int Id { get; set; }

    public int ClassSessionId { get; set; }
    public ClassSession ClassSession { get; set; } = null!;

    [Required, MaxLength(60)]
    public string ActionType { get; set; } = string.Empty;

    public DateOnly? PreviousDate { get; set; }
    public TimeOnly? PreviousStartTime { get; set; }
    public TimeOnly? PreviousEndTime { get; set; }
    public int? PreviousRoomId { get; set; }
    public int? PreviousStudentId { get; set; }

    public DateOnly? NewDate { get; set; }
    public TimeOnly? NewStartTime { get; set; }
    public TimeOnly? NewEndTime { get; set; }
    public int? NewRoomId { get; set; }
    public int? NewStudentId { get; set; }

    public int ChangedByUserId { get; set; }
    public User ChangedByUser { get; set; } = null!;

    public UserRole ChangedByRole { get; set; }

    [MaxLength(500)]
    public string? Reason { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public class StudentRequest
{
    public int Id { get; set; }

    public int StudentId { get; set; }
    public User Student { get; set; } = null!;

    public int TeacherId { get; set; }
    public User Teacher { get; set; } = null!;

    public int? ProposedTeacherId { get; set; }
    public User? ProposedTeacher { get; set; }

    public int ClassSessionId { get; set; }
    public ClassSession ClassSession { get; set; } = null!;

    public StudentRequestType RequestType { get; set; }
    public StudentRequestStatus Status { get; set; } = StudentRequestStatus.PendingReview;

    public DateOnly? ProposedDate { get; set; }
    public TimeOnly? ProposedStartTime { get; set; }
    public TimeOnly? ProposedEndTime { get; set; }
    public int? ProposedRoomId { get; set; }
    public Room? ProposedRoom { get; set; }

    [MaxLength(500)]
    public string Reason { get; set; } = string.Empty;

    public int? SupersededByRequestId { get; set; }

    [MaxLength(500)]
    public string? ReviewerNotes { get; set; }

    public int? ReviewedByUserId { get; set; }
    public User? ReviewedByUser { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ReviewedAt { get; set; }
}

public class FinancialTransaction
{
    public int Id { get; set; }

    public int ClassSessionId { get; set; }
    public ClassSession ClassSession { get; set; } = null!;

    public int? RecipientUserId { get; set; }
    public User? RecipientUser { get; set; }

    public FinancialTransactionType TransactionType { get; set; }

    [Column(TypeName = "numeric(18,2)")]
    public decimal Amount { get; set; }

    public bool IsAdjustment { get; set; }
    public int? RelatedAttendanceHistoryId { get; set; }

    [MaxLength(500)]
    public string? Description { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}

public class TeacherPayout
{
    public int Id { get; set; }

    public int TeacherId { get; set; }
    public User Teacher { get; set; } = null!;

    [Column(TypeName = "numeric(18,2)")]
    public decimal Amount { get; set; }

    public bool IsFullSettlement { get; set; }

    [MaxLength(500)]
    public string? Description { get; set; }

    public int PaidByUserId { get; set; }
    public User PaidByUser { get; set; } = null!;

    public DateTimeOffset PaidAt { get; set; }
}

public class UserNotification
{
    public int Id { get; set; }

    public int UserId { get; set; }
    public User User { get; set; } = null!;

    [Required, MaxLength(150)]
    public string Title { get; set; } = string.Empty;

    [Required, MaxLength(500)]
    public string Message { get; set; } = string.Empty;

    [MaxLength(50)]
    public string Category { get; set; } = "System";

    [MaxLength(300)]
    public string? ActionUrl { get; set; }

    public bool IsRead { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class AuditLog
{
    public int Id { get; set; }
    public int? UserId { get; set; }
    public UserRole? UserRole { get; set; }

    [Required, MaxLength(100)]
    public string Action { get; set; } = string.Empty;

    [Required, MaxLength(100)]
    public string EntityName { get; set; } = string.Empty;

    [MaxLength(64)]
    public string? EntityId { get; set; }

    [MaxLength(1000)]
    public string? Details { get; set; }

    [MaxLength(64)]
    public string? IpAddress { get; set; }

    public DateTimeOffset CreatedAt { get; set; }
}
