# VGNewsFa

Reads video game news RSS feeds, translates the headline and a short summary to Persian with Gemini,
and posts them to a Telegram channel. Only the headline, a short summary and a link to the source are posted.

## Deploy on GitHub Actions

1. Create a new GitHub repository (public = free, unlimited Actions minutes). Do not add a README or .gitignore.
2. Unzip this folder, open a terminal inside it and run:

       git init -b main
       git add .
       git commit -m "first commit"
       git remote add origin https://github.com/YOUR_USERNAME/YOUR_REPO.git
       git push -u origin main

3. In the repo: Settings > Secrets and variables > Actions > New repository secret. Add:
   - TELEGRAM_BOT_TOKEN   (from @BotFather; the bot must be an admin of your channel)
   - TELEGRAM_CHANNEL_ID  (for example @mychannel)
   - GEMINI_API_KEYS      (one key, or several separated by commas)
4. Open the Actions tab, choose "VGNewsFa" and click Run workflow. Open the run and read the "Run bot" log.
   A commit called "update state" with posted.json should appear. That file remembers what was already posted.
5. After that it runs by itself twice an hour. To change the schedule, edit the cron line in
   .github/workflows/run.yml (times are UTC; avoid minute 0). If you already ran the bot on your computer,
   copy your posted.json into this folder before step 2 so old news is not posted again.

If the save step fails with a 403 error: Settings > Actions > General > Workflow permissions > Read and write.
In a public repo GitHub disables schedules after 60 days without repository activity; if that happens, click Enable workflow.

## Settings (appsettings.json)

- Feeds: add or remove news sites, for example { "Name": "PC Gamer", "Url": "https://www.pcgamer.com/rss/" }
- ChannelSignature: text added at the end of every post, for example "📢 @mychannel". Empty = nothing.
- FirstRunPostCount: how many posts to send when there is no posted.json yet.
- GeminiModel: change it if Google renames the model.

## Run on your computer

    export TELEGRAM_BOT_TOKEN="..."
    export TELEGRAM_CHANNEL_ID="@mychannel"
    export GEMINI_API_KEYS="key1,key2"
    export PROXY_URL="http://127.0.0.1:PORT"   # optional, only if Telegram or Gemini are blocked for you
    dotnet run
