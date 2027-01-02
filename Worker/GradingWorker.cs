using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Shared.Constants;
using Shared.Contracts;
using Shared.Entities;
using Worker.Data;

namespace Worker;

public class GradingWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<GradingWorker> _logger;

    private IConnection? _connection;
    private IChannel? _channel;

    public GradingWorker(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<GradingWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var hostName = _configuration["RabbitMQ:HostName"] ?? RabbitMqConstants.HostName;
        var factory = new ConnectionFactory { HostName = hostName };

        _connection = await factory.CreateConnectionAsync(stoppingToken);
        _channel = await _connection.CreateChannelAsync(cancellationToken: stoppingToken);

        // Khai báo cả 2 queue (durable: true để tránh mất message)
        await _channel.QueueDeclareAsync(
            queue: RabbitMqConstants.GradingRequestedQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        await _channel.QueueDeclareAsync(
            queue: RabbitMqConstants.GradingCompletedQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        // Chỉ nhận 1 message mỗi lần chấm xong mới nhận tiếp
        await _channel.BasicQosAsync(prefetchSize: 0, prefetchCount: 1, global: false, cancellationToken: stoppingToken);

        // 1) Quét các bài nộp đang kẹt ở Submitted / Grading khi Worker vừa khởi động lại
        await SweepPendingSubmissionsAsync(stoppingToken);

        // 2) Bắt đầu lắng nghe queue RabbitMQ cho các bài nộp mới
        var consumer = new AsyncEventingBasicConsumer(_channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            await ProcessMessageAsync(ea, stoppingToken);
        };

        await _channel.BasicConsumeAsync(
            queue: RabbitMqConstants.GradingRequestedQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        _logger.LogInformation("GradingWorker đang lắng nghe queue '{Queue}'...", RabbitMqConstants.GradingRequestedQueue);

        // Giữ worker chạy cho tới khi bị hủy
        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    private async Task SweepPendingSubmissionsAsync(CancellationToken stoppingToken)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WorkerDbContext>();

        var pending = await db.Submissions
            .AsNoTracking()
            .Where(s => s.Status == SubmissionStatus.Submitted || s.Status == SubmissionStatus.Grading)
            .Select(s => new { s.Id, s.Content })
            .ToListAsync(stoppingToken);

        if (pending.Count == 0) return;

        _logger.LogInformation("Phát hiện {Count} bài nộp chưa chấm khi khởi động. Bắt đầu chấm bù...", pending.Count);

        foreach (var item in pending)
        {
            await GradeSubmissionAsync(item.Id, item.Content ?? string.Empty, stoppingToken);
        }
    }

    private async Task ProcessMessageAsync(BasicDeliverEventArgs ea, CancellationToken stoppingToken)
    {
        if (_channel is null) return;

        try
        {
            var json = Encoding.UTF8.GetString(ea.Body.ToArray());
            var evt = JsonSerializer.Deserialize<SubmissionCreatedEvent>(json);

            if (evt is null)
            {
                _logger.LogWarning("Message không hợp lệ, bỏ qua.");
                await _channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
                return;
            }

            _logger.LogInformation("Nhận yêu cầu chấm SubmissionId = {SubmissionId}", evt.SubmissionId);

            await GradeSubmissionAsync(evt.SubmissionId, evt.Content, stoppingToken);

            // Chỉ Ack sau khi đã lưu DB và publish xong
            await _channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi xử lý message chấm bài.");
            await _channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true, cancellationToken: stoppingToken);
        }
    }

    private async Task GradeSubmissionAsync(int submissionId, string content, CancellationToken stoppingToken)
    {
        if (_channel is null) return;

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WorkerDbContext>();

        var submission = await db.Submissions.FirstOrDefaultAsync(s => s.Id == submissionId, stoppingToken);
        if (submission is null)
        {
            _logger.LogWarning("Không tìm thấy SubmissionId = {SubmissionId} trong MySQL.", submissionId);
            return;
        }

        // Idempotency: nếu bài đã chấm xong thì bỏ qua
        if (submission.Status == SubmissionStatus.Graded)
        {
            _logger.LogInformation("SubmissionId = {SubmissionId} đã được chấm trước đó. Bỏ qua.", submissionId);
            return;
        }

        // Bước 1: Đánh dấu đang chấm
        submission.Status = SubmissionStatus.Grading;
        await db.SaveChangesAsync(stoppingToken);

        // Bước 2: Giả lập thời gian chấm bài (3 giây)
        await Task.Delay(3000, stoppingToken);

        // Bước 3: Chấm điểm giả lập theo độ dài nội dung
        var (score, feedback) = SimulateGrading(content);

        submission.Score = score;
        submission.Feedback = feedback;
        submission.Status = SubmissionStatus.Graded;
        submission.GradedAt = DateTime.UtcNow;
        await db.SaveChangesAsync(stoppingToken);

        // Bước 4: Phát sự kiện grading.completed sang NotificationService
        var gradedEvent = new SubmissionGradedEvent(
            submission.Id,
            submission.AssignmentId,
            submission.StudentId,
            score,
            feedback,
            submission.Status,
            submission.GradedAt.Value
        );

        var outBody = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(gradedEvent));
        var properties = new BasicProperties { Persistent = true };

        await _channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: RabbitMqConstants.GradingCompletedQueue,
            mandatory: false,
            basicProperties: properties,
            body: outBody,
            cancellationToken: stoppingToken);

        _logger.LogInformation("Chấm xong SubmissionId = {SubmissionId} | Điểm: {Score}", submission.Id, score);
    }

    private static (decimal Score, string Feedback) SimulateGrading(string content)
    {
        var length = content.Trim().Length;
        return length switch
        {
            < 20 => (4.0m, "Bài làm quá ngắn, cần trình bày chi tiết hơn."),
            < 80 => (7.0m, "Đáp ứng yêu cầu cơ bản, cấu trúc rõ ràng."),
            < 200 => (8.5m, "Bài làm tốt, giải thích khá đầy đủ."),
            _ => (9.5m, "Xuất sắc! Nội dung đầy đủ và chi tiết.")
        };
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_channel is not null) await _channel.CloseAsync(cancellationToken);
        if (_connection is not null) await _connection.CloseAsync(cancellationToken);
        await base.StopAsync(cancellationToken);
    }
}
