namespace FurBot.Messages;

internal sealed class PollingFailedMessage
{
    public required ulong ChannelId { get; init; }
}
