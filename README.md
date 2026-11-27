# Murmur

Push-to-talk speech-to-text for Windows. Hold a hotkey, speak, release — the transcript is typed wherever your cursor is.

Runs quietly in the system tray, with a minimal overlay pill while you dictate.

## Features

- **Hold-to-talk** — hold your hotkey, speak, release to paste. Double-tap for hands-free recording, or use toggle mode.
- **Types anywhere** — pastes at the cursor in any app, and restores your clipboard afterwards exactly as it was.
- **Fast** — audio is compressed to MP3 before upload, so transcription starts sooner.
- **Private by default** — audio goes only to *your own* Cloudflare Worker; nothing is shared with third parties. Transcript history stays on your machine and you control how long it's kept.
- **Yours to configure** — custom hotkey, microphone selection, silence trimming, history retention, light/dark theme.
- **Self-updating** — updates download in the background and apply on restart.

## How it works

Murmur is a small native Windows app (WPF / .NET 10) paired with a Cloudflare Worker you deploy yourself. The Worker proxies audio to [Whisper large-v3-turbo](https://developers.cloudflare.com/workers-ai/models/whisper-large-v3-turbo/) on Cloudflare Workers AI — 10,000 free neurons per day, which covers hours of dictation.

```
You hold hotkey → app records mic → MP3 upload → your Cloudflare Worker → Whisper → text pasted at cursor
```

## Setup

### 1. Deploy the Worker

You need a free [Cloudflare account](https://dash.cloudflare.com/sign-up).

```sh
cd worker
npm install
npx wrangler login
npx wrangler secret put AUTH_TOKEN   # choose a long random secret — this is your API key
npm run deploy
```

Note the Worker URL (`https://murmur.<you>.workers.dev`).

Optional, for live usage reporting in the app:

```sh
npx wrangler secret put CF_ACCOUNT_ID       # from the Workers & Pages overview page
npx wrangler secret put CF_ANALYTICS_TOKEN  # API token with Account Analytics: Read
npm run deploy
```

### 2. Install the app

Download `geobasinas.Murmur-win-Setup.exe` from [Releases](../../releases/latest) and run it. Windows SmartScreen will warn because the installer isn't code-signed — click **More info → Run anyway**.

On first launch, enter your Worker URL and the secret you chose. Pick a hotkey, and you're dictating.

## Usage

| Action | Result |
| --- | --- |
| Hold hotkey, speak, release | Transcribes and pastes at the cursor |
| Double-tap hotkey (hold mode) | Hands-free recording until you press again or click stop |
| Esc | Cancels the recording |
| Right-click tray icon | Dictate, pause, open, settings, quit |

If the target app runs as administrator, Windows blocks the paste — Murmur copies the text instead and tells you.

## Building from source

```sh
dotnet build                    # the app
cd worker && npm run typecheck  # the worker
```

Releases are built and published by GitHub Actions: bump `<Version>` in `app/Murmur.csproj`, push to `main`, and a new installer appears under Releases. Installed copies update themselves.

See [AGENTS.md](AGENTS.md) for architecture notes.

## License

[MIT](LICENSE)
