# Murmur

Murmur is push-to-talk dictation for Windows. Hold a hotkey, speak, release. Murmur pastes the transcript wherever your cursor is.

It lives in the system tray and stays out of the way. While you talk, a small pill shows that it is recording. When the text comes back, it lands in the app you were already using.

## Why it works this way

Murmur splits the job in two. A small WPF app on .NET 10 handles the microphone, hotkey, clipboard, and pasting. A Cloudflare Worker that you deploy yourself sends the audio to [Whisper large-v3-turbo](https://developers.cloudflare.com/workers-ai/models/whisper-large-v3-turbo/) on Workers AI.

That is more setup than a typical dictation app. It also means there is no Murmur-operated server in the middle. The Worker code is in this repository, and it does not store audio or transcripts. It is about a hundred lines of TypeScript, so you can read the whole transcription path yourself.

## What it does

- Records while you hold the hotkey, then transcribes and pastes on release.
- Supports hands-free recording with a double-tap or toggle mode.
- Restores your previous clipboard contents after pasting.
- Copies instead of pasting when Windows blocks input to an administrator app.
- Keeps transcript history on your machine. Audio clips are optional.
- Lets you change the hotkey, microphone, silence trimming, history retention, and theme.
- Downloads updates in the background and applies them when the app restarts.

## How transcription works

```text
hotkey -> microphone -> MP3 -> your Cloudflare Worker -> Whisper -> paste at cursor
```

The app records 16 kHz mono WAV and compresses it to 24 kbps MP3 before upload. If Windows does not have the Media Foundation MP3 encoder, it sends the WAV instead. The Worker streams the request body directly to Workers AI, so it does not spend its limited CPU time repacking audio.

Cloudflare's free Workers AI allowance is 10,000 neurons per day. Murmur estimates Whisper large-v3-turbo at 46.63 neurons per audio minute, which works out to roughly 3.5 hours of dictation per day. Treat that as an estimate. Cloudflare's meter is the one that counts.

## Set up

### 1. Deploy the Worker

You need a free [Cloudflare account](https://dash.cloudflare.com/sign-up).

```sh
cd worker
npm install
npx wrangler login
npx wrangler secret put AUTH_TOKEN
npm run deploy
```

When Wrangler asks for `AUTH_TOKEN`, enter a long random string. This is the API key the app will use. Do not reuse a password. Save it somewhere safe, then copy the Worker URL shown after deploy. It will look like `https://murmur.<you>.workers.dev`.

Usage reporting is optional. Without it, the app estimates usage from local recordings and shows the number with a `~` prefix. To use Cloudflare's account analytics instead:

```sh
npx wrangler secret put CF_ACCOUNT_ID
npx wrangler secret put CF_ANALYTICS_TOKEN
npm run deploy
```

`CF_ACCOUNT_ID` is on the Workers and Pages overview page. `CF_ANALYTICS_TOKEN` needs `Account Analytics: Read`.

### 2. Install the app

Download `geobasinas.Murmur-win-Setup.exe` from [the latest release](../../releases/latest) and run it.

The installer is not code-signed, so Windows SmartScreen will warn you. That warning is expected. Click "More info", then "Run anyway".

On first launch, enter the Worker URL and your `AUTH_TOKEN`. Pick a hotkey. After that, you can dictate.

## Daily use

| Action | Result |
| --- | --- |
| Hold hotkey, speak, release | Transcribes and pastes at the cursor |
| Double-tap hotkey in hold mode | Records hands-free until you press it again or click stop |
| Esc | Cancels the recording |
| Right-click tray icon | Shows dictate, pause, open, settings, and quit |

Murmur pastes by copying the transcript and sending `Ctrl+V`. Most Windows apps accept that. Some do not. Apps running as administrator block the injected keystroke, and a few programs use a different paste shortcut. When Murmur knows paste will be blocked, it copies the transcript instead and tells you.

## Privacy and local data

The Worker streams audio to Cloudflare Workers AI and returns the transcript. It does not write audio or transcripts to storage. Cloudflare processes the audio under your own account and its Workers AI terms.

Everything the app keeps is local:

- Settings, history, optional audio clips, and error logs live in `%LOCALAPPDATA%\Murmur`.
- The installer puts the app in `%LOCALAPPDATA%\geobasinas.Murmur`.
- Keeping those folders separate means an update or uninstall does not wipe your settings and history.

## Build it yourself

App:

```sh
dotnet build
dotnet run --project app
```

Worker:

```sh
cd worker
npm run typecheck
npm run dev
```

Local Worker development still calls the real Workers AI account.

## Release a new version

Bump `<Version>` in `app/Murmur.csproj`, then push to `main`. GitHub Actions builds the app, packs it with Velopack, and publishes a GitHub release. If a release for that version already exists, the workflow skips the publish step.

See [AGENTS.md](AGENTS.md) for architecture notes and implementation details.

## License

[MIT](LICENSE)
