using HamNavaMusic.Application.Common;
using HamNavaMusic.Domain.Entities;

namespace HamNavaMusic.Application.Interfaces;

public record PracticeAssignmentItemDto(
    int Id,
    int TeacherId,
    string TeacherName,
    int StudentId,
    string StudentName,
    int? EnrollmentId,
    int? InstrumentId,
    string? InstrumentName,
    int? ClassSessionId,
    string Title,
    string? LessonTopic,
    string Instructions,
    string? PracticeNotes,
    string? DueDateJalali,
    bool IsOverdue,
    PracticeAssignmentStatus Status,
    string StatusLabel,
    int StudentProgressPercent,
    string? StudentNotes,
    string? StudentSubmittedAtJalali,
    string? TeacherFeedback,
    string? TeacherReviewedAtJalali,
    string CreatedAtJalali);

public record SavePracticeAssignmentRequestDto(
    int? Id,
    int StudentId,
    int? InstrumentId,
    int? ClassSessionId,
    string Title,
    string? LessonTopic,
    string Instructions,
    string? PracticeNotes,
    string? DueDateJalali);

public record SubmitStudentPracticeProgressDto(
    int AssignmentId,
    int ProgressPercent,
    bool MarkCompleted,
    string? StudentNotes);

public record ReviewPracticeAssignmentDto(
    int AssignmentId,
    PracticeAssignmentStatus NewStatus,
    string? TeacherFeedback);

public interface IPracticeNotebookService
{
    Task<List<PracticeAssignmentItemDto>> GetAssignmentsAsync(
        int actorUserId,
        UserRole actorRole,
        int? studentIdFilter = null,
        PracticeAssignmentStatus? statusFilter = null,
        CancellationToken ct = default);

    Task<ServiceResult> SaveAssignmentByTeacherAsync(
        int teacherId,
        SavePracticeAssignmentRequestDto req,
        CancellationToken ct = default);

    Task<ServiceResult> SubmitProgressByStudentAsync(
        int studentId,
        SubmitStudentPracticeProgressDto req,
        CancellationToken ct = default);

    Task<ServiceResult> ReviewAssignmentByTeacherAsync(
        int teacherId,
        ReviewPracticeAssignmentDto req,
        CancellationToken ct = default);
}
