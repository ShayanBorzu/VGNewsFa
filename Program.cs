using System.Net;
using System.Text.Json;
using VGNewsFa;

var cfgPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
var cfg = JsonSerializer.Deserialize<AppConfig>(
              File.ReadAllText(cfgPath),
              new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
          ?? throw new InvalidOperationException("appsettings.json is empty");

static string Env(string name)
{
    var v = Environment.GetEnvironmentVariable(name);
    if (string.IsNullOrWhiteSpace(v))
        throw new InvalidOperationException($"Missing environment variable {name}");
    return v.Trim();
}

static HttpClient MakeClient(string? proxy)
{
    var handler = new HttpClientHandler { AutomaticDecompression = DecompressionMethods.All };
    if (!string.IsNullOrWhiteSpace(proxy))
    {
        handler.Proxy = new WebProxy(proxy);
        handler.UseProxy = true;
    }
    var c = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
    c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (compatible; VGNewsFa/1.0)");
    return c;
}

var botToken = Env("TELEGRAM_BOT_TOKEN");
var channelId = Env("TELEGRAM_CHANNEL_ID");   // @channelusername or -100xxxxxxxxxx
// One or more Gemini keys, separated by commas. GEMINI_API_KEY (single key) still works too.
var geminiKeys = new[] { "GEMINI_API_KEYS", "GEMINI_API_KEY" }
    .Select(n => Environment.GetEnvironmentVariable(n))
    .Where(v => !string.IsNullOrWhiteSpace(v))
    .SelectMany(v => v!.Split(new[] { ',', ';', '\n', '\r', ' ' },
        StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
    .Distinct()
    .ToArray();
if (geminiKeys.Length == 0)
    throw new InvalidOperationException("Missing environment variable GEMINI_API_KEYS");
Console.WriteLine($"Using {geminiKeys.Length} Gemini key(s)");
var proxyUrl = Environment.GetEnvironmentVariable("PROXY_URL");   // optional, http://host:port or socks5://host:port

using var plainHttp = MakeClient(null);        // for RSS feeds
using var netHttp = MakeClient(proxyUrl);      // for Telegram and Gemini

var reader = new RssReader(plainHttp, cfg.SummaryMaxChars);
var translator = new GeminiTranslator(netHttp, geminiKeys, cfg.GeminiModel);
var poster = new TelegramPoster(netHttp, botToken, channelId, cfg);
var store = new PostedStore(cfg.StateFile);
var ct = CancellationToken.None;

// 1) read every feed
var all = new List<NewsItem>();
foreach (var feed in cfg.Feeds)
{
    try
    {
        var items = await reader.ReadAsync(feed, ct);
        Console.WriteLine($"{feed.Name}: {items.Count} items");
        all.AddRange(items);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"{feed.Name}: failed to read feed - {ex.Message}");
    }
}

// quick summary per site, so it is clear why something was or was not posted
var logCutoff = DateTimeOffset.UtcNow.AddHours(-cfg.MaxItemAgeHours);
Console.WriteLine(store.IsNew
    ? "No posted.json yet: first run, only the newest items will be posted"
    : "Using the existing posted.json (delete it to start fresh)");
foreach (var g in all.GroupBy(i => i.Source))
{
    var already = g.Count(i => store.Contains(i.Id));
    var tooOld = store.IsNew ? 0 : g.Count(i => !store.Contains(i.Id) && i.Published < logCutoff);
    var fresh2 = g.Count() - already - tooOld;
    Console.WriteLine($"  {g.Key}: {g.Count()} items, {already} already posted, {tooOld} older than {cfg.MaxItemAgeHours}h, {fresh2} new");
}

// 2) work out what is new
var fresh = all
    .DistinctBy(i => i.Id)
    .Where(i => !store.Contains(i.Id))
    .OrderByDescending(i => i.Published)
    .ToList();

List<NewsItem> queue;
if (store.IsNew)
{
    // first run: post only the newest few, mark the rest as seen so the channel isn't flooded
    queue = fresh.Take(cfg.FirstRunPostCount).ToList();
    foreach (var old in fresh.Skip(cfg.FirstRunPostCount)) store.Add(old.Id);
}
else
{
    var cutoff = DateTimeOffset.UtcNow.AddHours(-cfg.MaxItemAgeHours);
    foreach (var old in fresh.Where(i => i.Published < cutoff)) store.Add(old.Id);
    queue = fresh.Where(i => i.Published >= cutoff).ToList();
}

// oldest first, so the channel reads in the right order
queue = queue.OrderBy(i => i.Published).Take(cfg.MaxPostsPerRun).ToList();
Console.WriteLine($"{queue.Count} item(s) to post");

// 3) translate and post
foreach (var item in queue)
{
    Console.WriteLine($"Working on item from {item.Source}: {item.Title}");
    var tr = await translator.TranslateAsync(item, ct);
    if (tr is null)
    {
        Console.WriteLine($"Skipped (translation failed, will retry next run) from {item.Source}: {item.Title}");
        if (translator.AllKeysUnavailable)
        {
            Console.WriteLine("All Gemini keys are exhausted, stopping this run");
            break;
        }
        continue;
    }

    if (await poster.PostAsync(item, tr, ct))
    {
        store.Add(item.Id);
        store.Save();
        Console.WriteLine($"Posted from {item.Source}: {item.Title}");
    }
    else
    {
        Console.WriteLine($"Post failed (from {item.Source}), will retry next run: {item.Title}");
    }

    await Task.Delay(TimeSpan.FromSeconds(3), ct);   // stay well under Telegram's channel rate limit
}

store.Save();
