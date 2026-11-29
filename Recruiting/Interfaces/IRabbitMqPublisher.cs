namespace Recruiting.Interfaces;

public interface IRabbitMqPublisher
{
    Task PublishParseJobAsync(int parseJobId, CancellationToken ct = default);
}
