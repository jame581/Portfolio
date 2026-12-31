using System.Net;
using System.Text.RegularExpressions;

namespace Portfolio.Services;

public enum FeedKind { Said, Released }

public sealed record FeedEntry(
    FeedKind Kind, string Project, string Text, string Source, string Url,
    DateTimeOffset At, string? ImageUrl, string? ImageAlt);

/// <summary>Decides what the patch notes show. No network, no Blazor.</summary>
public static partial class FeedRules
{
    private const int MaxPerKind = 4;
    private const int MaxAgeDays = 90;

    private static readonly HashSet<string> GameTags = new(StringComparer.OrdinalIgnoreCase)
        { "gamedev", "godotengine", "indiedev", "screenshotsaturday", "pixelart" };

    private static readonly HashSet<string> OffTopicTags = new(StringComparer.OrdinalIgnoreCase)
        { "claudecode", "aicoding", "genai", "mcp", "githubcopilot" };

    /// <summary>Posts naming one of my projects always count. The rest need a game tag.</summary>
    public static bool IsWanted(string text, IReadOnlyCollection<string> tags) =>
        MyProjects().IsMatch(text)
        || tags.Any(t => MyProjects().IsMatch(t))
        || (tags.Any(GameTags.Contains) && !tags.Any(OffTopicTags.Contains));

    /// <summary>Turns a post into plain text and drops the hashtags at its end.</summary>
    public static string PlainText(string html)
    {
        var text = LineBreaks().Replace(html, "\n");
        text = WebUtility.HtmlDecode(Markup().Replace(text, ""));
        text = EndHashtags().Replace(text, "");
        return ExtraLines().Replace(text, "\n").Trim();
    }

    public static IReadOnlyList<FeedEntry> Pick(IEnumerable<FeedEntry> all, DateTimeOffset now)
    {
        var recent = all.Where(e => e.At >= now.AddDays(-MaxAgeDays)).OrderByDescending(e => e.At).ToList();
        var said = recent.Where(e => e.Kind == FeedKind.Said).Take(MaxPerKind);
        var released = recent.Where(e => e.Kind == FeedKind.Released).DistinctBy(e => e.Project).Take(MaxPerKind);
        return said.Concat(released).OrderByDescending(e => e.At).ToList();
    }

    [GeneratedRegex(@"\b(chivalric ?quest|godotprompter|markd|half-?life ?caffeine|logseq ?brain)\b", RegexOptions.IgnoreCase)]
    private static partial Regex MyProjects();

    [GeneratedRegex(@"<br\s*/?>|</p>", RegexOptions.IgnoreCase)]
    private static partial Regex LineBreaks();

    [GeneratedRegex(@"<[^>]*>")]
    private static partial Regex Markup();

    [GeneratedRegex(@"(?:(?<!\S)#(?=\w*\p{L})\w+\s*)+$")]
    private static partial Regex EndHashtags();

    [GeneratedRegex(@"\s*\n\s*")]
    private static partial Regex ExtraLines();
}
