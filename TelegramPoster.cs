using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;

namespace VGNewsFa;

public sealed class TelegramPoster(HttpClient http, string token, string chatId, AppConfig cfg)
{
    // Invisible direction marks, so English and Persian text mix in the right order:
    // RLM keeps a line right-to-left even when it starts with English,
    // LRM keeps the "#" attached to an English hashtag.
    const string Rtl = "\u200F";
    const string Ltr = "\u200E";

    public async Task<bool> PostAsync(NewsItem item, Translated t, CancellationToken ct)
    {
        if (!string.IsNullOrEmpty(item.ImageUrl))
        {
            var caption = BuildText(item, t, 1024);
            var ok = await CallAsync("sendPhoto", new
            {
                chat_id = chatId,
                photo = item.ImageUrl,
                caption,
                parse_mode = "HTML"
            }, ct);
            if (ok) return true;
            Console.WriteLine("sendPhoto failed, falling back to a text message");
        }

        var text = BuildText(item, t, 4096);
        return await CallAsync("sendMessage", new
        {
            chat_id = chatId,
            text,
            parse_mode = "HTML",
            link_preview_options = new { is_disabled = true }
        }, ct);
    }

    /// <summary>
    /// Layout:
    ///   🎮 Site name (link to the post) • 📅 Persian date
    ///
    ///   📰 «Title in bold»
    ///
    ///   quoted summary (2-3 lines)
    ///
    ///   🏷 #hashtags
    ///
    ///   📢 channel signature (optional, left-to-right: emoji first, then the ID)
    /// </summary>
    string BuildText(NewsItem item, Translated t, int limit)
    {
        var date = PersianDate.Format(item.Published);
        var header = $"{Rtl}🎮 <a href=\"{WebUtility.HtmlEncode(item.Link)}\">{WebUtility.HtmlEncode(item.Source)}</a>{Rtl}  •  📅 {date}";
        var title = $"{Rtl}📰 <b>{cfg.QuoteOpen}{WebUtility.HtmlEncode(t.Title)}{cfg.QuoteClose}</b>";
        var footer = $"{Rtl}🏷 " + string.Join(" ", BuildHashtags(item, t).Select(WrapTag));
        var signature = string.IsNullOrWhiteSpace(cfg.ChannelSignature)
            ? ""
            : $"\n\n{Ltr}{WebUtility.HtmlEncode(cfg.ChannelSignature.Trim())}";

        var summary = Shorten(t.Summary, cfg.SummaryOutputMaxChars);

        while (true)
        {
            var body = string.IsNullOrWhiteSpace(summary)
                ? ""
                : $"<blockquote>{Rtl}{WebUtility.HtmlEncode(summary)}</blockquote>\n\n";
            // extra blank lines before the hashtags
            var text = $"{header}\n\n{title}\n\n{body}\n{footer}{signature}";
            if (text.Length <= limit || summary.Length < 40) return text;
            summary = Shorten(summary, (int)(summary.Length * 0.85));
        }
    }

    static string WrapTag(string tag) =>
        tag.Length > 1 && char.IsAsciiLetter(tag[1]) ? Ltr + tag + Rtl : tag + Rtl;

    List<string> BuildHashtags(NewsItem item, Translated t)
    {
        var tags = new List<string>();

        void Add(string raw)
        {
            var s = Regex.Replace(raw.Trim().TrimStart('#'), @"[\s\-]+", "_");
            s = Regex.Replace(s, @"[^\p{L}\p{N}_\u200c]", "").Trim('_');
            if (s.Length < 2) return;
            var tag = "#" + s;
            if (!tags.Contains(tag, StringComparer.OrdinalIgnoreCase)) tags.Add(tag);
        }

        Add(cfg.Hashtag);
        Add(item.Source);
        foreach (var h in t.Hashtags.Take(cfg.MaxExtraHashtags)) Add(h);
        return tags;
    }

    static string Shorten(string s, int max)
    {
        s = s.Trim();
        if (s.Length <= max) return s;

        var cut = s[..max];
        var end = cut.LastIndexOfAny(new[] { '.', '!', '?', '؟' });
        if (end > max / 2) return cut[..(end + 1)];

        var space = cut.LastIndexOf(' ');
        return (space > 0 ? cut[..space] : cut).TrimEnd() + "…";
    }

    async Task<bool> CallAsync(string method, object payload, CancellationToken ct)
    {
        for (var attempt = 1; attempt <= 2; attempt++)
        {
            try
            {
                using var resp = await http.PostAsJsonAsync($"https://api.telegram.org/bot{token}/{method}", payload, ct);
                if (resp.IsSuccessStatusCode) return true;

                var body = await resp.Content.ReadAsStringAsync(ct);
                if ((int)resp.StatusCode == 429 && attempt == 1)
                {
                    await Task.Delay(TimeSpan.FromSeconds(10), ct);
                    continue;
                }
                Console.WriteLine($"Telegram {method} error {(int)resp.StatusCode}: {body}");
                return false;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Telegram {method} request failed: {ex.Message}");
                return false;
            }
        }
        return false;
    }
}
