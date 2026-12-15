using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace VGNewsFa;

/// <summary>
/// Translates news with Gemini. Accepts several API keys: it uses the first one that works
/// and switches to the next when a key hits its limit.
/// </summary>
public sealed class GeminiTranslator
{
    const string SystemPrompt =
        "You translate English video game news into natural, fluent Persian (Farsi) for a Telegram news channel. " +
        "The input is a JSON object with the fields \"title\" and \"summary\". " +
        "Reply with a JSON object with exactly three fields: " +
        "\"title\": the Persian translation of the headline. " +
        "\"summary\": a very short Persian news blurb of at most two short sentences (about 200 characters), based only on the given summary; an empty string if the input summary is empty. " +
        "\"hashtags\": an array of 1 to 3 short hashtags about the main game, company or platform, without the # sign and without spaces (use underscores) both in english and persian. " +
        "Keep game titles, studio names, platform names and product names in English (Latin script) inside the Persian text. " +
        "Keep numbers, dates ( change the dates to Jalali) and prices accurate. Use Persian quotation marks « » instead of straight quotes. Use a neutral news tone. Do not add facts, opinions or commentary.";

    readonly HttpClient _http;
    readonly string[] _keys;
    readonly string _model;
    readonly DateTimeOffset[] _cooldownUntil;
    readonly bool[] _dead;

    public GeminiTranslator(HttpClient http, string[] keys, string model)
    {
        _http = http;
        _keys = keys;
        _model = model;
        _cooldownUntil = new DateTimeOffset[keys.Length];
        _dead = new bool[keys.Length];
    }

    /// <summary>True when every key has hit its daily limit or is invalid.</summary>
    public bool AllKeysUnavailable => _dead.All(d => d);

    int PickKey()
    {
        var now = DateTimeOffset.UtcNow;
        for (var i = 0; i < _keys.Length; i++)
            if (!_dead[i] && _cooldownUntil[i] <= now)
                return i;
        return -1;
    }

    public async Task<Translated?> TranslateAsync(NewsItem item, CancellationToken ct)
    {
        var input = JsonSerializer.Serialize(new { title = item.Title, summary = item.Summary });
        var body = new
        {
            systemInstruction = new { parts = new[] { new { text = SystemPrompt } } },
            contents = new[] { new { role = "user", parts = new[] { new { text = input } } } },
            generationConfig = new { temperature = 0.3, responseMimeType = "application/json" }
        };
        var url = $"https://generativelanguage.googleapis.com/v1beta/models/{_model}:generateContent";
        var waited = false;

        for (var attempt = 0; attempt < _keys.Length * 3 + 3; attempt++)
        {
            var k = PickKey();
            if (k < 0)
            {
                var alive = Enumerable.Range(0, _keys.Length).Where(i => !_dead[i]).ToList();
                if (alive.Count == 0) return null;

                var wait = alive.Min(i => _cooldownUntil[i]) - DateTimeOffset.UtcNow;
                if (wait < TimeSpan.Zero) wait = TimeSpan.Zero;
                if (waited || wait > TimeSpan.FromSeconds(75)) return null;

                waited = true;
                Console.WriteLine($"All Gemini keys are busy, waiting {wait.TotalSeconds:0}s");
                await Task.Delay(wait + TimeSpan.FromSeconds(1), ct);
                continue;
            }

            try
            {
                using var req = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(body) };
                req.Headers.Add("x-goog-api-key", _keys[k]);
                using var resp = await _http.SendAsync(req, ct);
                var raw = await resp.Content.ReadAsStringAsync(ct);
                var code = (int)resp.StatusCode;

                if (code == 429)
                {
                    var daily = raw.Contains("PerDay", StringComparison.OrdinalIgnoreCase);
                    if (daily) _dead[k] = true;
                    else _cooldownUntil[k] = DateTimeOffset.UtcNow.AddSeconds(65);
                    Console.WriteLine($"Gemini key #{k + 1} {(daily ? "hit its daily limit" : "is rate limited")}, switching to the next key");
                    continue;
                }
                if (code is 401 or 403 || (code == 400 && raw.Contains("API key not valid", StringComparison.OrdinalIgnoreCase)))
                {
                    _dead[k] = true;
                    Console.WriteLine($"Gemini key #{k + 1} was rejected ({code}), switching to the next key");
                    continue;
                }
                if (code >= 500)
                {
                    _cooldownUntil[k] = DateTimeOffset.UtcNow.AddSeconds(10);
                    Console.WriteLine($"Gemini returned {code} for key #{k + 1}, trying again");
                    continue;
                }
                if (!resp.IsSuccessStatusCode)
                {
                    Console.WriteLine($"Gemini error {code}: {raw}");
                    return null;
                }

                using var doc = JsonDocument.Parse(raw);
                var text = doc.RootElement.GetProperty("candidates")[0]
                    .GetProperty("content").GetProperty("parts")[0]
                    .GetProperty("text").GetString();
                if (string.IsNullOrWhiteSpace(text)) return null;

                using var inner = JsonDocument.Parse(text);
                var root = inner.RootElement;
                var title = root.GetProperty("title").GetString()?.Trim();
                var summary = root.TryGetProperty("summary", out var s) ? s.GetString()?.Trim() ?? "" : "";

                var tags = new List<string>();
                if (root.TryGetProperty("hashtags", out var h) && h.ValueKind == JsonValueKind.Array)
                    foreach (var tag in h.EnumerateArray())
                        if (tag.GetString() is { Length: > 0 } t) tags.Add(t);

                // Safety check: the title must actually contain Persian/Arabic script
                if (string.IsNullOrEmpty(title) || !Regex.IsMatch(title, @"\p{IsArabic}"))
                {
                    Console.WriteLine($"Gemini did not return Persian text for: {item.Title}");
                    return null;
                }
                return new Translated(title, summary, tags);
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Translation attempt failed: {ex.Message}");
                await Task.Delay(TimeSpan.FromSeconds(3), ct);
            }
        }
        return null;
    }
}
