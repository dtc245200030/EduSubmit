using System.Text;
using System.Text.Json;
using RabbitMQ.Client;
using Shared.Constants;
using Shared.Contracts;

namespace Server.Services;

public interface IRabbitMqPublisher
{
    Task PublishSubmissionCreatedAsync(SubmissionCreatedEvent evt);
}

public class RabbitMqPublisher : IRabbitMqPublisher
{
    private readonly string _hostName;

    public RabbitMqPublisher(IConfiguration configuration)
    {
        _hostName = configuration["RabbitMQ:HostName"] ?? RabbitMqConstants.HostName;
    }

    public async Task PublishSubmissionCreatedAsync(SubmissionCreatedEvent evt)
    {
        var factory = new ConnectionFactory { HostName = _hostName };
        await using var connection = await factory.CreateConnectionAsync();
        await using var channel = await connection.CreateChannelAsync();

        await channel.QueueDeclareAsync(
            queue: RabbitMqConstants.GradingRequestedQueue,
            durable: true,
            exclusive: false,
            autoDelete: false,
            arguments: null
        );

        var json = JsonSerializer.Serialize(evt);
        var body = Encoding.UTF8.GetBytes(json);

        var properties = new BasicProperties { Persistent = true };

        await channel.BasicPublishAsync(
            exchange: string.Empty,
            routingKey: RabbitMqConstants.GradingRequestedQueue,
            mandatory: false,
            basicProperties: properties,
            body: body
        );
    }
}
