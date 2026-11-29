using CommunityToolkit.Mvvm.Messaging;
using FurBot.Clients;
using FurBot.Configuration;
using FurBot.Database;
using FurBot.Database.Entities;
using FurBot.Types.Gelbooru;
using FurBot.Types.Polling;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace FurBot.Services.Polling;

internal sealed class GelbooruPollingService : PollingServiceBase
{
    private readonly IOptionsMonitor<GelbooruOptions> _gelbooruOptions;
    private readonly IGelbooruClient _gelbooruClient;
    private readonly IFurbotContext _dbContext;

    public GelbooruPollingService(IMessenger messenger,
        IOptionsMonitor<PollingServiceOptions> options,
        IOptionsMonitor<GelbooruOptions> gelbooruOptions,
        IGelbooruClient gelbooruClient,
        IFurbotContext dbContext)
        : base(messenger, options)
    {
        _gelbooruOptions = gelbooruOptions;
        _gelbooruClient = gelbooruClient;
        _dbContext = dbContext;
    }

    protected override async Task<Dictionary<ulong, IEnumerable<Post>>> PollAsync(CancellationToken ct = default)
    {
        _gelbooruClient.Init();

        Dictionary<ulong, string> queries = _gelbooruOptions.CurrentValue.Queries;
        List<IGrouping<string, KeyValuePair<ulong, string>>> groups = queries.GroupBy(x => x.Value).ToList();

        IEnumerable<Task<(string Query, IEnumerable<Post> Posts)>> tasks = groups.Select(async group =>
            (Query: group.Key, Posts: await GetPostsForQueryAsync(group.Key, ct)));

        (string Query, IEnumerable<Post> Posts)[] results = await Task.WhenAll(tasks);

        Dictionary<string, IEnumerable<Post>> resultsByQuery = results.ToDictionary(x => x.Query, x => x.Posts);

        return queries.ToDictionary(x => x.Key, x => resultsByQuery[x.Value]);
    }

    private async Task<IEnumerable<Post>> GetPostsForQueryAsync(string query, CancellationToken ct = default)
    {
        IEnumerable<GelbooruPost> posts = await _gelbooruClient.GetPostsAsync(query,
            _gelbooruOptions.CurrentValue.PostLimit,
            ct);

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
