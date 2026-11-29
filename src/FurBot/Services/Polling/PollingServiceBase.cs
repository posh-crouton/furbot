using CommunityToolkit.Mvvm.Messaging;
using FurBot.Configuration;
using FurBot.Messages;
using FurBot.Types.Polling;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace FurBot.Services.Polling;

internal abstract class PollingServiceBase : BackgroundService
{
    private readonly IMessenger _messenger;
    private readonly IOptionsMonitor<PollingServiceOptions> _options;

    protected PollingServiceBase(IMessenger messenger, IOptionsMonitor<PollingServiceOptions> options)
    {
        _messenger = messenger;
        _options = options;
    }

    protected abstract Task<Dictionary<ulong, IEnumerable<Post>>> PollAsync(CancellationToken ct = default);

    protected void PublishPollingFailures(IEnumerable<ulong> channelIds)
    {
        foreach (ulong channelId in channelIds)
        {
            _messenger.Send(new PollingFailedMessage { ChannelId = channelId });
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            DateTimeOffset cutoff = DateTimeOffset.UtcNow - TimeSpan.FromMilliseconds(_options.CurrentValue.IntervalMs);
            Dictionary<ulong, IEnumerable<Post>> posts = await PollAsync(stoppingToken);

            foreach (KeyValuePair<ulong, IEnumerable<Post>> kvp in posts)
            {
                foreach (Post post in kvp.Value)
                {
                    if (post.CreatedAt < cutoff)
                    {
                        continue;
                    }

                    _messenger.Send(new PostPublishedMessage { Post = post, ChannelId = kvp.Key });
                }
            }

            await Task.Delay(_options.CurrentValue.IntervalMs, stoppingToken);
        }
    }
}
