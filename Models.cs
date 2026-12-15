namespace VGNewsFa;

public sealed class AppConfig
{
    public List<FeedConfig> Feeds { get; set; } = new();
    public string StateFile { get; set; } = "posted.json";
    public int MaxPostsPerRun { get; set; } = 10;
    public int FirstRunPostCount { get; set; } = 3;
    public int MaxItemAgeHours { get; set; } = 48;

    /// <summary>Max length of the English summary that is sent to Gemini.</summary>
    public int SummaryMaxChars { get; set; } = 350;

    /// <summary>Max length of the Persian summary shown in the post (about 2-3 lines).</summary>
    public int SummaryOutputMaxChars { get; set; } = 260;

    public string GeminiModel { get; set; } = "gemini-flash-lite-latest";
    public string Hashtag { get; set; } = "#اخبار_بازی";
    public int MaxExtraHashtags { get; set; } = 3;
    public string QuoteOpen { get; set; } = "«";
    public string QuoteClose { get; set; } = "»";

    /// <summary>Text added at the very end of every post, for example "📢 @mychannel". Leave empty to add nothing.</summary>
    public string ChannelSignature { get; set; } = "";
}

public sealed class FeedConfig
{
    public string Name { get; set; } = "";
    public string Url { get; set; } = "";
}

public sealed record NewsItem(
    string Id,
    string Source,
    string Title,
    string Summary,
    string Link,
    string? ImageUrl,
    DateTimeOffset Published);

public sealed record Translated(string Title, string Summary, List<string> Hashtags);
