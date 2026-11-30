using HamNavaMusic.Application.Common;
using HamNavaMusic.Application.Interfaces;
using HamNavaMusic.Domain.Entities;
using HamNavaMusic.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace HamNavaMusic.Infrastructure.Services;

public class PracticeNotebookService(
    HamNavaDbContext db,
    IJalaliDateService jalali,
    IDashboardNavigationService nav) : IPracticeNotebookService
{
    private readonly HamNavaDbContext _db = db;
    private readonly IJalaliDateService _jalali = jalali;
    private readonly IDashboardNavigationService _nav = nav;

    public async Task<List<PracticeAssignmentItemDto>> GetAssignmentsAsync(
        int actorUserId,
        UserRole actorRole,
        int? studentIdFilter = null,
        PracticeAssignmentStatus? statusFilter = null,
        CancellationToken ct = default)
    {
        var query = _db.PracticeAssignments
            .AsNoTracking()
            .Include(a => a.Teacher)
            .Include(a => a.Student)
            .Include(a => a.Instrument)
            .AsQueryable();

        if (actorRole == UserRole.Teacher)
            query = query.Where(a => a.TeacherId == actorUserId);
        else if (actorRole == UserRole.Student)
            query = query.Where(a => a.StudentId == actorUserId);
        else if (actorRole != UserRole.Admin)
            return [];

        if (studentIdFilter.HasValue && actorRole != UserRole.Student)
            query = query.Where(a => a.StudentId == studentIdFilter.Value);

        if (statusFilter.HasValue)
            query = query.Where(a => a.Status == statusFilter.Value);

        var today = _jalali.TodayIran();
        var items = await query
            .OrderByDescending(a => a.CreatedAt)
            .Take(250)
            .ToListAsync(ct);

        return items.Select(a => new PracticeAssignmentItemDto(
            a.Id,
            a.TeacherId,
            a.Teacher.FullName,
            a.StudentId,
            a.Student.FullName,
            a.EnrollmentId,
            a.InstrumentId,
            a.Instrument?.Name,
            a.ClassSessionId,
            a.Title,
            a.LessonTopic,
            a.Instructions,
            a.PracticeNotes,
            a.DueDate.HasValue ? _jalali.FormatJalaliDate(a.DueDate.Value) : null,
            a.DueDate.HasValue && a.DueDate.Value < today && a.Status != PracticeAssignmentStatus.Completed,
            a.Status,
            GetStatusLabel(a.Status),
            a.StudentProgressPercent,
            a.StudentNotes,
            a.StudentSubmittedAt.HasValue ? _jalali.FormatJalaliDateTime(a.StudentSubmittedAt.Value) : null,
            a.TeacherFeedback,
            a.TeacherReviewedAt.HasValue ? _jalali.FormatJalaliDateTime(a.TeacherReviewedAt.Value) : null,
            _jalali.FormatJalaliDateTime(a.CreatedAt))).ToList();
    }

    public async Task<ServiceResult> SaveAssignmentByTeacherAsync(
        int teacherId,
        SavePracticeAssignmentRequestDto req,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(req.Title) || string.IsNullOrWhiteSpace(req.Instructions))
            return new ServiceResult(false, "عنوان و دستورالعمل تمرین الزامی است.");

        var enrollment = await _db.StudentEnrollments
            .AsNoTracking()
            .Where(e => e.TeacherId == teacherId && e.StudentId == req.StudentId)
            .OrderByDescending(e => e.IsActive)
            .ThenByDescending(e => e.UpdatedAt)
            .FirstOrDefaultAsync(ct);

        if (enrollment is null)
            return new ServiceResult(false, "شما فقط مجاز به ثبت تمرین برای هنرجویان خودتان هستید.");

        DateOnly? dueDate = null;
        if (!string.IsNullOrWhiteSpace(req.DueDateJalali))
        {
            if (!_jalali.TryParseJalali(req.DueDateJalali, out var parsed))
                return new ServiceResult(false, "تاریخ مهلت تمرین جلالی معتبر نیست.");
            dueDate = parsed;
        }

        var now = DateTimeOffset.UtcNow;
        PracticeAssignment? entity;
        var isNew = !(req.Id is > 0);
        if (!isNew)
        {
            entity = await _db.PracticeAssignments.FirstOrDefaultAsync(
                a => a.Id == req.Id!.Value && a.TeacherId == teacherId, ct);
            if (entity is null)
                return new ServiceResult(false, "تکلیف تمرینی مورد نظر یافت نشد.");
        }
        else
        {
            entity = new PracticeAssignment
            {
                TeacherId = teacherId,
                StudentId = req.StudentId,
                EnrollmentId = enrollment.Id,
                Status = PracticeAssignmentStatus.Pending,
                CreatedAt = now
            };
            _db.PracticeAssignments.Add(entity);
        }

        entity.InstrumentId = req.InstrumentId ?? enrollment.InstrumentId;
        entity.ClassSessionId = req.ClassSessionId;
        entity.Title = req.Title.Trim();
        entity.LessonTopic = req.LessonTopic?.Trim();
        entity.Instructions = req.Instructions.Trim();
        entity.PracticeNotes = req.PracticeNotes?.Trim();
        entity.DueDate = dueDate;
        entity.UpdatedAt = now;

        await _db.SaveChangesAsync(ct);

        if (isNew)
        {
            await _nav.NotifyUserAsync(req.StudentId, "تکلیف تمرینی جدید",
                $"استاد تمرین «{entity.Title}» را در دفتر تمرین شما ثبت کرد.",
                "Practice", "/Student/Dashboard/Practice", ct);
        }

        return new ServiceResult(true, isNew ? "تمرین جدید در دفتر هنرجو ثبت شد." : "تمرین با موفقیت ویرایش شد.", entity.Id);
    }

    public async Task<ServiceResult> SubmitProgressByStudentAsync(
        int studentId,
        SubmitStudentPracticeProgressDto req,
        CancellationToken ct = default)
    {
        var entity = await _db.PracticeAssignments
            .Include(a => a.Student)
            .FirstOrDefaultAsync(a => a.Id == req.AssignmentId && a.StudentId == studentId, ct);

        if (entity is null)
            return new ServiceResult(false, "تکلیف تمرینی یافت نشد.");

        var progress = Math.Clamp(req.ProgressPercent, 0, 100);
        var now = DateTimeOffset.UtcNow;

        entity.StudentProgressPercent = req.MarkCompleted ? 100 : progress;
        entity.StudentNotes = req.StudentNotes?.Trim();
        entity.StudentSubmittedAt = now;
        entity.Status = req.MarkCompleted
            ? PracticeAssignmentStatus.Submitted
            : (progress > 0 ? PracticeAssignmentStatus.InProgress : PracticeAssignmentStatus.Pending);
        entity.UpdatedAt = now;

        await _db.SaveChangesAsync(ct);

        await _nav.NotifyUserAsync(entity.TeacherId, "گزارش تمرین هنرجو",
            $"{entity.Student.FullName} گزارش پیشرفت تمرین «{entity.Title}» ({PersianTextHelper.ToPersianDigits(entity.StudentProgressPercent)}٪) را ثبت کرد.",
            "Practice", "/Teacher/Dashboard/Practice", ct);

        return new ServiceResult(true, req.MarkCompleted ? "تمرین به عنوان انجام‌شده ارسال شد." : "گزارش پیشرفت تمرین ذخیره شد.");
    }

    public async Task<ServiceResult> ReviewAssignmentByTeacherAsync(
        int teacherId,
        ReviewPracticeAssignmentDto req,
        CancellationToken ct = default)
    {
        var entity = await _db.PracticeAssignments
            .FirstOrDefaultAsync(a => a.Id == req.AssignmentId && a.TeacherId == teacherId, ct);

        if (entity is null)
            return new ServiceResult(false, "تکلیف تمرینی یافت نشد.");

        var now = DateTimeOffset.UtcNow;
        entity.Status = req.NewStatus;
        if (req.NewStatus == PracticeAssignmentStatus.Completed)
            entity.StudentProgressPercent = 100;
        entity.TeacherFeedback = req.TeacherFeedback?.Trim();
        entity.TeacherReviewedAt = now;
        entity.UpdatedAt = now;

        await _db.SaveChangesAsync(ct);

        await _nav.NotifyUserAsync(entity.StudentId, "بازخورد استاد روی تمرین",
            $"استاد روی تمرین «{entity.Title}» نظر و وضعیت جدید ثبت کرد.",
            "Practice", "/Student/Dashboard/Practice", ct);

        return new ServiceResult(true, "بازخورد و وضعیت تمرین ثبت شد.");
    }

    private static string GetStatusLabel(PracticeAssignmentStatus s) => s switch
    {
        PracticeAssignmentStatus.Pending => "در انتظار شروع",
        PracticeAssignmentStatus.InProgress => "در حال تمرین",
        PracticeAssignmentStatus.Submitted => "ارسال‌شده برای بررسی استاد",
        PracticeAssignmentStatus.NeedsRevision => "نیازمند تمرین بیشتر",
        PracticeAssignmentStatus.Completed => "تکمیل و تأییدشده",
        _ => "نامشخص"
    };
}
