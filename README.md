# VGNewsFa

A .NET 9 console app that reads video game news RSS feeds, translates headlines and short summaries into Persian (Farsi) using the Google Gemini API, and posts formatted updates to a Telegram channel.

## Features

- **RSS Feed Aggregation** — Reads and cleans HTML from configured RSS feeds (IGN, PC Gamer, GameSpot, and Eurogamer by default) and extracts article links, publication dates, summaries, and images.
- **Gemini AI Translation** — Translates headlines and short summaries into natural Persian while preserving game, studio, and platform names in English, generating 1–3 relevant hashtags, and verifying that the output contains Persian/Arabic script.
- **Multi-Key Rotation & Retry Handling** — Accepts one or more Gemini API keys (`GEMINI_API_KEYS` or `GEMINI_API_KEY`) and automatically rotates past rate-limited (`429`), exhausted, or rejected (`401`/`403`) keys.
- **Rich Telegram Formatting** — Posts articles with images via `sendPhoto` (falling back to `sendMessage` if no image is available or sending fails), includes the source link, Jalali (Solar Hijri) date in Tehran time, HTML `<blockquote>` summary, hashtags, optional channel signature, and Unicode bidi marks for proper Persian/English alignment.
- **State Deduplication** — Tracks posted article URLs and timestamps in `posted.json` (trimmed to the 3,000 most recent entries) to prevent duplicate posts and avoid flooding the channel on the first run.
- **Optional Proxy Support** — Routes Telegram and Gemini HTTP requests through an optional `PROXY_URL` (HTTP or SOCKS5 proxy address) while fetching RSS feeds directly.

## Tech Stack & Requirements

- .NET 9.0 SDK
- `System.ServiceModel.Syndication` (`9.0.0`)
- A Telegram bot token from `@BotFather` (with the bot added as an administrator of the target channel)
- At least one Google Gemini API key

## Running Locally

Set the required environment variables and run the project:

```bash
export TELEGRAM_BOT_TOKEN="your-telegram-bot-token"
export TELEGRAM_CHANNEL_ID="@yourchannel"   # or numeric ID like -100xxxxxxxxxx
export GEMINI_API_KEYS="key1,key2"          # comma/semicolon/space/newline-separated; GEMINI_API_KEY also works
export PROXY_URL="your-proxy-url"           # optional HTTP or SOCKS5 proxy for Telegram and Gemini requests

dotnet run --project VGNewsFa.csproj -c Release
```

On the first run (when `posted.json` does not exist yet), only the newest `FirstRunPostCount` items are posted and older items are marked as seen. Subsequent runs post unseen items newer than `MaxItemAgeHours` (oldest first), up to `MaxPostsPerRun`, with a 3-second delay between Telegram posts.

## GitHub Actions Deployment

The repository includes `.github/workflows/run.yml` to run the bot on GitHub Actions and commit updated `posted.json` state back to the repository:

1. Go to **Settings → Secrets and variables → Actions → New repository secret** and add:
   - `TELEGRAM_BOT_TOKEN` — Your bot token from `@BotFather`
   - `TELEGRAM_CHANNEL_ID` — Target channel username (e.g., `@mychannel`) or numeric ID
   - `GEMINI_API_KEYS` — One or more Gemini API keys separated by commas
2. Ensure **Settings → Actions → General → Workflow permissions** is set to **Read and write permissions** so the workflow can commit `posted.json` (`update state`).
3. Open the **Actions** tab, select **VGNewsFa**, and click **Run workflow**.

> **Note:** `.github/workflows/run.yml` is currently configured with `workflow_dispatch` (manual trigger only). To run it automatically on a schedule, add a `schedule` block with a `cron` expression (UTC) under `on:`.

## Configuration (`appsettings.json`)

| Key | Default / Example | Description |
| :--- | :--- | :--- |
| `Feeds` | IGN, PC Gamer, GameSpot, Eurogamer | Array of `{ "Name", "Url" }` RSS feed objects to poll |
| `StateFile` | `"posted.json"` | Path to the JSON file storing already-seen article URLs |
| `MaxPostsPerRun` | `10` | Maximum number of items posted per execution |
| `FirstRunPostCount` | `8` (`3` in code default) | Number of newest items posted when `StateFile` does not exist |
| `MaxItemAgeHours` | `48` | Ignores unseen items older than this many hours |
| `SummaryMaxChars` | `350` | Maximum length of the English summary sent to Gemini |
| `SummaryOutputMaxChars` | `260` | Maximum length of the Persian summary shown in the post |
| `GeminiModel` | `"gemini-flash-lite-latest"` | Gemini model identifier used for translation |
| `Hashtag` | `"#اخبار_بازی"` | Primary hashtag included on every post |
| `MaxExtraHashtags` | `3` | Maximum additional hashtags accepted from Gemini output |
| `QuoteOpen` / `QuoteClose` | `"«"` / `"»"` | Quotation marks wrapping the translated headline |
| `ChannelSignature` | `"📢 @VGNewsFa"` | Optional footer appended to each post (leave empty to omit) |

## Project Structure

- `Program.cs` — Entry point, configuration/env loading, pipeline orchestration, and rate-limit delays
- `Models.cs` — `AppConfig`, `FeedConfig`, `NewsItem`, and `Translated` records/classes
- `RssReader.cs` — RSS/Atom feed fetching, HTML cleanup, and image URL extraction
- `GeminiTranslator.cs` — Gemini API client with multi-key rotation, cooldown tracking, and Persian output validation
- `TelegramPoster.cs` — Telegram Bot API posting (`sendPhoto` / `sendMessage`), bidi formatting, and hashtag building
- `PersianDate.cs` — Jalali (Solar Hijri) date formatting in Tehran time with Persian digits
- `PostedStore.cs` — Atomic JSON persistence and trimming for seen article URLs
- `.github/workflows/run.yml` — GitHub Actions workflow for running the bot and committing state
