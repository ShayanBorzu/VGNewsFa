using System.Net;
using System.ServiceModel.Syndication;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace VGNewsFa;

public sealed class RssReader(HttpClient http, int summaryMaxChars)
{
    public async Task<List<NewsItem>> ReadAsync(FeedConfig feed, CancellationToken ct)
    {
        var bytes = await http.GetByteArrayAsync(feed.Url, ct);
        using var ms = new MemoryStream(bytes);
        using var xml = XmlReader.Create(ms, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore });
        var syn = SyndicationFeed.Load(xml);

        var list = new List<NewsItem>();
        foreach (var e in syn.Items)
        {
            var link = e.Links.FirstOrDefault(l => l.RelationshipType is null or "alternate")?.Uri?.ToString()
                       ?? e.Links.FirstOrDefault()?.Uri?.ToString();
            if (string.IsNullOrWhiteSpace(link)) continue;

            var title = WebUtility.HtmlDecode(e.Title?.Text ?? "").Trim();
            if (title.Length == 0) continue;

            var html = e.Summary?.Text ?? (e.Content as TextSyndicationContent)?.Text ?? "";
            var summary = CleanHtml(html, summaryMaxChars);
            var image = FindImage(e, html);

            var published = e.PublishDate != default ? e.PublishDate : e.LastUpdatedTime;
            if (published == default) published = DateTimeOffset.UtcNow;

            list.Add(new NewsItem(link, feed.Name, title, summary, link, image, published));
        }
        return list;
    }

    static string? FindImage(SyndicationItem item, string html)
    {
        foreach (var l in item.Links)
            if (l.RelationshipType == "enclosure" && (l.MediaType?.StartsWith("image") ?? false))
                return l.Uri.ToString();

        foreach (var ext in item.ElementExtensions)
        {
            if (ext.OuterName is not ("thumbnail" or "content")) continue;
            var el = ext.GetObject<XElement>();
            var url = el.Attribute("url")?.Value;
            var type = el.Attribute("type")?.Value;
            var medium = el.Attribute("medium")?.Value;
            if (!string.IsNullOrEmpty(url)
                && (type is null || type.StartsWith("image"))
                && (medium is null || medium == "image"))
                return url;
        }

        var m = Regex.Match(html, "<img[^>]+src=[\"']([^\"']+)[\"']", RegexOptions.IgnoreCase);
        return m.Success ? WebUtility.HtmlDecode(m.Groups[1].Value) : null;
    }

    static string CleanHtml(string html, int max)
    {
        var t = Regex.Replace(html, "<[^>]+>", " ");
        t = WebUtility.HtmlDecode(t);
        t = Regex.Replace(t, @"\s+", " ").Trim();
        if (t.Length <= max) return t;

        var cut = t[..max];
        var end = cut.LastIndexOfAny(new[] { '.', '!', '?' });
        if (end > max / 2) return cut[..(end + 1)];

        var space = cut.LastIndexOf(' ');
        return (space > 0 ? cut[..space] : cut).TrimEnd() + "…";
    }
}
