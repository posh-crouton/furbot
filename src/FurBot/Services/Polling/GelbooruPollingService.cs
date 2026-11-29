using CommunityToolkit.Mvvm.Messaging;
using FurBot.Clients;
using FurBot.Configuration;
using FurBot.Database;
using FurBot.Database.Entities;
using FurBot.Types.Gelbooru;
using FurBot.Types.Polling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace FurBot.Services.Polling;

internal sealed class GelbooruPollingService : PollingServiceBase
{
    private readonly IOptionsMonitor<GelbooruOptions> _gelbooruOptions;
    private readonly IGelbooruClient _gelbooruClient;
    private readonly IFurbotContext _dbContext;
    private readonly ILogger<GelbooruPollingService> _logger;

    public GelbooruPollingService(IMessenger messenger,
        IOptionsMonitor<PollingServiceOptions> options,
        IOptionsMonitor<GelbooruOptions> gelbooruOptions,
        IGelbooruClient gelbooruClient,
        IFurbotContext dbContext,
        ILogger<GelbooruPollingService> logger)
        : base(messenger, options)
    {
        _gelbooruOptions = gelbooruOptions;
        _gelbooruClient = gelbooruClient;
        _dbContext = dbContext;
        _logger = logger;
    }

    protected override async Task<Dictionary<ulong, IEnumerable<Post>>> PollAsync(CancellationToken ct = default)
    {
        _gelbooruClient.Init();

        Dictionary<ulong, string> queries = _gelbooruOptions.CurrentValue.Queries;
        var results = new Dictionary<ulong, IEnumerable<Post>>();
        var tasks = queries.GroupBy(x => x.Value, x => x.Key).Select(async group =>
        {
            try
            {
                var posts = await _gelbooruClient.GetPostsAsync(group.Key, _gelbooruOptions.CurrentValue.PostLimit, ct);
                return (Channels: group, Posts: posts);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.LogWarning(ex, "Polling failed for query {Query}", group.Key);
                PublishPollingFailures(group);

                return (Channels: group, Posts: (IEnumerable<GelbooruPost>)[]);
            }
        });

        foreach (var (channels, posts) in await Task.WhenAll(tasks))
        {
            IEnumerable<Post> channelPosts = await ProcessPostsAsync(posts, ct);
            Post[] channelPostsArray = channelPosts.ToArray();
            foreach (ulong channelId in channels)
            {
                results.Add(channelId, channelPostsArray);
            }
        }

        return results;
    }

    private async Task<IEnumerable<Post>> ProcessPostsAsync(IEnumerable<GelbooruPost> posts, CancellationToken ct)
    {
        var results = new List<Post>();
        foreach (GelbooruPost post in posts)
        {
            if (await DedupeAsync(post, ct) is null)
            {
                continue;
            }

            results.Add(new Post
            {
                CreatedAt = post.CreatedAt,
                Title = $"By {string.Join(", ", post.Tags.Artist)}",
                ImageUri = post.File.Url ?? string.Empty,
                SourceWebsiteName = _gelbooruOptions.CurrentValue.InstanceName,
                PostUri = $"{_gelbooruOptions.CurrentValue.InstanceUri}/posts/{post.Id}"
            });
        }

        return results;
    }

    private async Task<GelbooruPost?> DedupeAsync(GelbooruPost post, CancellationToken ct = default)
    {
        if (await _dbContext.Posts.AnyAsync(x => x.Id == post.Id
                && x.InstanceUri == _gelbooruOptions.CurrentValue.InstanceUri
                && x.Md5 == post.Md5, ct))
        {
            return null;
        }

        await _dbContext.Posts.AddAsync(new PostEntity
        {
            InstanceUri = _gelbooruOptions.CurrentValue.InstanceUri,
            Id = post.Id,
            Md5 = post.Md5
        }, ct);

        _ = await _dbContext.SaveChangesAsync(ct);
        return post;
    }
}
