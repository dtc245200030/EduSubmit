namespace Shared.Contracts;

/// <summary>
/// Server -> RabbitMQ (grading.requested) -> Worker
/// </summary>
public record SubmissionCreatedEvent(
    int SubmissionId,
    int AssignmentId,
    int StudentId,
    string Content,
    DateTime SubmittedAt
);

/// <summary>
/// Worker -> RabbitMQ (grading.completed) -> NotificationService
/// </summary>
public record SubmissionGradedEvent(
    int SubmissionId,
    int AssignmentId,
    int StudentId,
    decimal Score,
    string Feedback,
    string Status,
    DateTime GradedAt
);
