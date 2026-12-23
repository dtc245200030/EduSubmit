using Microsoft.EntityFrameworkCore;
using Server.Data;
using Server.Services;
using Shared.Contracts;
using Shared.Entities;

var builder = WebApplication.CreateBuilder(args);

// 1. Cấu hình MySQL với Pomelo EF Core
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("Missing DefaultConnection in appsettings.json");

builder.Services.AddDbContext<EduSubmitDbContext>(options =>
    options.UseMySql(connectionString, ServerVersion.AutoDetect(connectionString)));

// 2. Đăng ký RabbitMQ Publisher
builder.Services.AddSingleton<IRabbitMqPublisher, RabbitMqPublisher>();

// 3. Bật CORS (hữu ích khi test API từ client/web)
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod());
});

var app = builder.Build();

app.UseCors();
app.UseDefaultFiles(); // Tự động trỏ "/" vào wwwroot/index.html
app.UseStaticFiles();  // Phục vụ css/js trong wwwroot

// API 1: GET /assignments - Tra cứu danh sách bài tập
app.MapGet("/assignments", async (EduSubmitDbContext db) =>
{
    var assignments = await db.Assignments
        .OrderBy(a => a.DueDate)
        .ToListAsync();
    return Results.Ok(assignments);
});

// API 2: POST /assignments/{id}/submissions - Nộp bài
app.MapPost("/assignments/{id:int}/submissions", async (
    int id,
    CreateSubmissionRequest request,
    EduSubmitDbContext db,
    IRabbitMqPublisher publisher) =>
{
    if (string.IsNullOrWhiteSpace(request.Content))
        return Results.BadRequest(new { message = "Nội dung bài nộp không được để trống." });

    var assignmentExists = await db.Assignments.AnyAsync(a => a.Id == id);
    if (!assignmentExists)
        return Results.NotFound(new { message = $"Không tìm thấy bài tập ID = {id}." });

    var studentExists = await db.Students.AnyAsync(s => s.Id == request.StudentId);
    if (!studentExists)
        return Results.NotFound(new { message = $"Không tìm thấy sinh viên ID = {request.StudentId}." });

    var submission = new Submission
    {
        AssignmentId = id,
        StudentId = request.StudentId,
        Content = request.Content,
        SubmittedAt = DateTime.UtcNow,
        Status = SubmissionStatus.Submitted
    };

    db.Submissions.Add(submission);
    await db.SaveChangesAsync();

    // Phát sự kiện vào RabbitMQ (bất đồng bộ)
    var evt = new SubmissionCreatedEvent(
        submission.Id,
        submission.AssignmentId,
        submission.StudentId,
        submission.Content,
        submission.SubmittedAt
    );
    await publisher.PublishSubmissionCreatedAsync(evt);

    var response = new SubmissionResponse(
        submission.Id,
        submission.AssignmentId,
        submission.StudentId,
        submission.Content,
        submission.SubmittedAt,
        submission.Status,
        submission.Score,
        submission.Feedback,
        submission.GradedAt
    );

    // Trả 202 Accepted vì bài sẽ được Worker chấm bất đồng bộ
    return Results.Accepted($"/submissions/{submission.Id}", response);
});

// API 3: GET /submissions/{id} - Tra cứu kết quả 1 bài nộp
app.MapGet("/submissions/{id:int}", async (int id, EduSubmitDbContext db) =>
{
    var submission = await db.Submissions.FindAsync(id);
    if (submission is null)
        return Results.NotFound(new { message = $"Không tìm thấy bài nộp ID = {id}." });

    return Results.Ok(new SubmissionResponse(
        submission.Id,
        submission.AssignmentId,
        submission.StudentId,
        submission.Content,
        submission.SubmittedAt,
        submission.Status,
        submission.Score,
        submission.Feedback,
        submission.GradedAt
    ));
});

// API 4: GET /students/{studentId}/submissions - Lịch sử nộp bài của sinh viên
app.MapGet("/students/{studentId:int}/submissions", async (int studentId, EduSubmitDbContext db) =>
{
    var submissions = await db.Submissions
        .Where(s => s.StudentId == studentId)
        .OrderByDescending(s => s.SubmittedAt)
        .Select(s => new SubmissionResponse(
            s.Id,
            s.AssignmentId,
            s.StudentId,
            s.Content,
            s.SubmittedAt,
            s.Status,
            s.Score,
            s.Feedback,
            s.GradedAt
        ))
        .ToListAsync();

    return Results.Ok(submissions);
});

app.Run();
