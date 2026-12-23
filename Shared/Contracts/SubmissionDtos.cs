namespace Shared.Contracts;

public record CreateSubmissionRequest(int StudentId, string Content);

public record SubmissionResponse(
    int Id,
    int AssignmentId,
    int StudentId,
    string Content,
    DateTime SubmittedAt,
    string Status,
    decimal? Score,
    string? Feedback,
    DateTime? GradedAt
);
