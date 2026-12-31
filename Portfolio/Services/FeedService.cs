using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.JSInterop;

namespace Portfolio.Services;

public sealed record ReleaseInfo(string Version, string Url, DateTimeOffset At);

/// <summary>
/// Reads my public feeds in the visitor's browser: posts, releases and new games.
/// Every source may fail or hang on its own without hurting the others.
/// </summary>
public sealed partial class FeedService(HttpClient http, IJSRuntime js)
{
    private const string CacheKey = "portfolio-feed";
    private const string BlueskyHandle = "jame581.bsky.social";
    private static readonly TimeSpan SourceTimeout = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan CacheTime = TimeSpan.FromHours(1);

    // When a source did not answer, ask again soon.
    private static readonly TimeSpan IncompleteCacheTime = TimeSpan.FromMinutes(5);

    private static readonly (string Repo, string Name)[] Projects =
    {
        ("GodotPrompter", "GodotPrompter"),
        ("Markd", "Markd"),
        ("HalfLifeCaffeine", "HalfLife Caffeine"),
        ("LogseqBrain", "Logseq Brain"),
    };

    private sealed record Saved(DateTimeOffset At, bool Complete, List<FeedEntry> Entries, Dictionary<string, ReleaseInfo> Releases);

    private Task? _loading;

    public IReadOnlyList<FeedEntry> Entries { get; private set; } = [];

    /// <summary>Latest release by GitHub repository name.</summary>
    public IReadOnlyDictionary<string, ReleaseInfo> Releases { get; private set; } = new Dictionary<string, ReleaseInfo>();

    public event Action? Changed;

    /// <summary>Loads once, however many sections ask. Never throws.</summary>
    public Task EnsureLoadedAsync() => _loading ??= LoadAsync();

    private async Task LoadAsync()
    {
        var data = await ReadSavedAsync();
        if (data is null)
        {
            var postsTask = PostsAsync();
            var gamesTask = Guard(GamesAsync);
            var releases = await Task.WhenAll(Projects.Select(p => Guard(ct => ReleaseAsync(p.Repo, p.Name, ct))));

            var posts = await postsTask;
            var games = await gamesTask;

            List<FeedEntry> entries = [.. posts ?? [], .. games ?? []];
            var latest = new Dictionary<string, ReleaseInfo>();
            foreach (var release in releases)
            {
                if (release is not { } r) continue;
                latest[r.Repo] = r.Info;
                entries.Add(r.Entry);
            }

            var complete = posts is not null && games is not null && releases.All(r => r is not null);
            data = new Saved(DateTimeOffset.UtcNow, complete, entries, latest);
            if (entries.Count > 0)
                await js.TryInvokeVoidAsync("sessionStorage.setItem", CacheKey, JsonSerializer.Serialize(data));
        }

        Entries = FeedRules.Pick(data.Entries, DateTimeOffset.UtcNow);
        Releases = data.Releases;
        Changed?.Invoke();
    }

    private async Task<Saved?> ReadSavedAsync()
    {
        var json = await js.TryInvokeAsync<string?>("sessionStorage.getItem", CacheKey);
        if (string.IsNullOrEmpty(json)) return null;
        try
        {
            var saved = JsonSerializer.Deserialize<Saved>(json);
            if (saved is not { Entries: not null, Releases: not null }) return null;
            return DateTimeOffset.UtcNow - saved.At < (saved.Complete ? CacheTime : IncompleteCacheTime) ? saved : null;
        }
        catch (JsonException) { return null; }
    }

    // One source, with its own time limit. Null means it did not answer properly.
    private static async Task<T?> Guard<T>(Func<CancellationToken, Task<T?>> source) where T : class
    {
        using var limit = new CancellationTokenSource(SourceTimeout);
        try { return await source(limit.Token); }
        catch (Exception) { return null; } // whatever a source sends, the others still show
    }

    // Both networks carry the same posts, so Bluesky only steps in when Mastodon is down.
    private async Task<List<FeedEntry>?> PostsAsync() => await Guard(MastodonAsync) ?? await Guard(BlueskyAsync);

    private async Task<List<FeedEntry>?> MastodonAsync(CancellationToken ct)
    {
        using var doc = await JsonAsync("https://mastodon.gamedev.place/api/v1/accounts/111485374827905534/statuses?limit=40&exclude_replies=true&exclude_reblogs=true", ct);
        var entries = new List<FeedEntry>();
        foreach (var post in doc.RootElement.EnumerateArray())
        {
            if (post.GetProperty("sensitive").GetBoolean()) continue;
            var text = FeedRules.PlainText(post.GetProperty("content").GetString() ?? "");
            var tags = post.GetProperty("tags").EnumerateArray().Select(t => t.GetProperty("name").GetString() ?? "").ToList();
            var url = Link(post, "url");
            if (text.Length == 0 || url is null || !FeedRules.IsWanted(text, tags)) continue;

            var media = post.GetProperty("media_attachments").EnumerateArray().FirstOrDefault();
            entries.Add(new(FeedKind.Said, "", text, "Mastodon", url, post.GetProperty("created_at").GetDateTimeOffset(),
                Link(media, "preview_url"), Text(media, "description")));
        }
        return entries;
    }

    private async Task<List<FeedEntry>?> BlueskyAsync(CancellationToken ct)
    {
        using var doc = await JsonAsync($"https://public.api.bsky.app/xrpc/app.bsky.feed.getAuthorFeed?actor={BlueskyHandle}&limit=50&filter=posts_no_replies", ct);
        var entries = new List<FeedEntry>();
        foreach (var item in doc.RootElement.GetProperty("feed").EnumerateArray())
        {
            if (item.TryGetProperty("reason", out _)) continue; // a repost
            var post = item.GetProperty("post");
            var record = post.GetProperty("record");
            var tags = new List<string>();
            if (record.TryGetProperty("facets", out var facets))
                foreach (var feature in facets.EnumerateArray().SelectMany(f => f.GetProperty("features").EnumerateArray()))
                    if (Text(feature, "tag") is { } tag) tags.Add(tag);

            var text = FeedRules.PlainText(WebUtility.HtmlEncode(record.GetProperty("text").GetString() ?? ""));
            if (text.Length == 0 || !FeedRules.IsWanted(text, tags)) continue;

            string? image = null, alt = null;
            if (post.TryGetProperty("embed", out var embed))
            {
                image = Link(embed, "thumbnail");
                alt = Text(embed, "alt");
                if (embed.TryGetProperty("images", out var images) && images.EnumerateArray().FirstOrDefault() is { ValueKind: JsonValueKind.Object } first)
                    (image, alt) = (Link(first, "thumb"), Text(first, "alt"));
            }
            var id = post.GetProperty("uri").GetString()!.Split('/')[^1];
            entries.Add(new(FeedKind.Said, "", text, "Bluesky", $"https://bsky.app/profile/{BlueskyHandle}/post/{id}",
                record.GetProperty("createdAt").GetDateTimeOffset(), image, alt));
        }
        return entries;
    }

    private sealed record ProjectRelease(string Repo, ReleaseInfo Info, FeedEntry Entry);

    private async Task<ProjectRelease?> ReleaseAsync(string repo, string name, CancellationToken ct)
    {
        using var doc = await JsonAsync($"https://api.github.com/repos/jame581/{repo}/releases?per_page=5", ct);
        foreach (var release in doc.RootElement.EnumerateArray())
        {
            if (release.GetProperty("draft").GetBoolean() || release.GetProperty("prerelease").GetBoolean()) continue;
            var info = new ReleaseInfo(
                release.GetProperty("tag_name").GetString()!,
                Link(release, "html_url") ?? "https://github.com/jame581/" + repo,
                release.GetProperty("published_at").GetDateTimeOffset());
            // "v1.7.0 \u2014 Crash fixes" becomes "HalfLife Caffeine v1.7.0: Crash fixes".
            var title = (Text(release, "name") ?? "").Split(" \u2014 ", 2);
            var text = $"{name} {info.Version}" + (title.Length == 2 ? $": {title[1]}" : "");
            return new(repo, info, new(FeedKind.Released, name, text, "GitHub", info.Url, info.At, null, null));
        }
        return null;
    }

    private async Task<List<FeedEntry>?> GamesAsync(CancellationToken ct)
    {
        var xml = await http.GetStringAsync("https://itch.io/games/newest/by-jame581.xml", ct);
        var entries = new List<FeedEntry>();
        foreach (Match item in Items().Matches(xml))
        {
            string Field(string tag) => WebUtility.HtmlDecode(Regex.Match(item.Value, $"<{tag}>(.*?)</{tag}>", RegexOptions.Singleline).Groups[1].Value).Trim();
            var title = Brackets().Replace(Field("title"), "").Trim();
            var link = Field("link");
            if (title.Length == 0 || !link.StartsWith("https://", StringComparison.Ordinal)) continue;
            if (!DateTimeOffset.TryParse(Field("pubDate"), System.Globalization.CultureInfo.InvariantCulture, out var at)) continue;
            entries.Add(new(FeedKind.Released, title, $"{title}, a new game to play", "itch.io", link, at, null, null));
        }
        return entries;
    }

    private async Task<JsonDocument> JsonAsync(string url, CancellationToken ct)
    {
        await using var stream = await http.GetStreamAsync(url, ct);
        return await JsonDocument.ParseAsync(stream, cancellationToken: ct);
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    private static string? Link(JsonElement element, string name) =>
        Text(element, name) is { } url && url.StartsWith("https://", StringComparison.Ordinal) ? url : null;

    [GeneratedRegex("<item>.*?</item>", RegexOptions.Singleline)]
    private static partial Regex Items();

    [GeneratedRegex(@"\s*\[[^\]]*\]")]
    private static partial Regex Brackets();
}
