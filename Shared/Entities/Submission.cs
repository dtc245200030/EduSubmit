namespace Shared.Entities;

public class Submission
{
    public int Id { get; set; }
    public int AssignmentId { get; set; }
    public int StudentId { get; set; }
    public string Content { get; set; } = string.Empty;
    public DateTime SubmittedAt { get; set; } = DateTime.UtcNow;
    public string Status { get; set; } = SubmissionStatus.Submitted;
    public decimal? Score { get; set; }
    public string? Feedback { get; set; }
    public DateTime? GradedAt { get; set; }
}

public static class SubmissionStatus
{
    public const string Submitted = "Submitted";
    public const string Grading = "Grading";
    public const string Graded = "Graded";
    public const string Failed = "Failed";
}
