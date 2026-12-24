using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.SignalR;
using NotificationService.Hubs;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Shared.Constants;
using Shared.Contracts;

namespace NotificationService.Services;

public class GradingCompletedConsumer : BackgroundService
{
    private readonly IHubContext<NotificationHub> _hubContext;
    private readonly IConfiguration _configuration;
    private readonly ILogger<GradingCompletedConsumer> _logger;

    private IConnection? _connection;
    private IChannel? _channel;

    public GradingCompletedConsumer(
        IHubContext<NotificationHub> hubContext,
        IConfiguration configuration,
        ILogger<GradingCompletedConsumer> logger)
    {
        _hubContext = hubContext;
        _configuration = configuration;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var hostName = _configuration["RabbitMQ:HostName"] ?? RabbitMqConstants.HostName;
        var factory = new ConnectionFactory { HostName = hostName };

        _connection = await factory.CreateConnectionAsync(stoppingToken);
        _channel = await _connection.CreateChannelAsync(cancellationToken: stoppingToken);

        await _channel.QueueDeclareAsync(
            queue: RabbitMqConstants.GradingCompletedQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null,
            cancellationToken: stoppingToken);

        var consumer = new AsyncEventingBasicConsumer(_channel);
        consumer.ReceivedAsync += async (_, ea) =>
        {
            await ProcessEventAsync(ea, stoppingToken);
        };

        await _channel.BasicConsumeAsync(
            queue: RabbitMqConstants.GradingCompletedQueue,
            autoAck: false,
            consumer: consumer,
            cancellationToken: stoppingToken);

        _logger.LogInformation("NotificationService đang lắng nghe queue '{Queue}'...", RabbitMqConstants.GradingCompletedQueue);

        await Task.Delay(Timeout.Infinite, stoppingToken);
    }

    private async Task ProcessEventAsync(BasicDeliverEventArgs ea, CancellationToken stoppingToken)
    {
        if (_channel is null) return;

        try
        {
            var json = Encoding.UTF8.GetString(ea.Body.ToArray());
            var evt = JsonSerializer.Deserialize<SubmissionGradedEvent>(json);

            if (evt is not null)
            {
                var groupName = $"student-{evt.StudentId}";
                await _hubContext.Clients.Group(groupName)
                    .SendAsync("SubmissionGraded", evt, cancellationToken: stoppingToken);

                _logger.LogInformation(
                    "Đã gửi thông báo realtime cho {Group} | SubmissionId = {SubmissionId} | Score = {Score}",
                    groupName, evt.SubmissionId, evt.Score);
            }

            await _channel.BasicAckAsync(ea.DeliveryTag, multiple: false, cancellationToken: stoppingToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lỗi khi gửi thông báo realtime.");
            await _channel.BasicNackAsync(ea.DeliveryTag, multiple: false, requeue: true, cancellationToken: stoppingToken);
        }
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_channel is not null) await _channel.CloseAsync(cancellationToken);
        if (_connection is not null) await _connection.CloseAsync(cancellationToken);
        await base.StopAsync(cancellationToken);
    }
}
