# Murmur

Push-to-talk speech-to-text for Windows. Hold a hotkey, speak, release; the transcript is pasted at the cursor.

## Layout
- `app/` — Windows desktop app. C# / .NET 10 / WPF (`net10.0-windows`).
- `worker/` — Cloudflare Worker. Receives MP3 or WAV audio, runs `@cf/openai/whisper-large-v3-turbo` on Workers AI, returns `{ text, words }`.
- `Murmur.slnx` — solution file.

## Commands
- Build app: `dotnet build` (from repo root)
- Run app: `dotnet run --project app`
- Worker type check: `npm run typecheck` (in `worker/`)
- Worker local dev: `npm run dev` (in `worker/`; Workers AI calls hit the real account)
- Regenerate Worker types after editing `wrangler.jsonc`: `npm run types`
- Deploy Worker: `npx wrangler secret put AUTH_TOKEN` once, then `npm run deploy`
- Release app: bump `<Version>` in `app/Murmur.csproj`, push to `main`; `.github/workflows/release.yml` builds, packs with Velopack (`vpk`, packId `geobasinas.Murmur`) and publishes a GitHub release. Skips if the tag already exists.
- Local pack test: `dotnet publish app/Murmur.csproj -c Release -o publish -r win-x64 --self-contained true` then `vpk pack -u geobasinas.Murmur --packTitle Murmur --mainExe Murmur.exe -v <ver> -p publish --icon app/Assets/murmur.ico`

## Worker API
- Auth: `Authorization: Bearer <AUTH_TOKEN>` on every request; 401 otherwise.
- `GET /` → `{ ok: true, limit: 10000, neurons? , usageError? }` (connection test + today's account-wide Workers AI neurons, UTC day).
  - `neurons` is only present when the optional secrets `CF_ACCOUNT_ID` and `CF_ANALYTICS_TOKEN` (API token with Account Analytics: Read) are set; it comes from the GraphQL Analytics dataset `aiInferenceAdaptiveGroups.sum.totalNeurons` (not officially documented; may lag a few minutes).
  - Without them the app estimates usage from local recordings (46.63 neurons per audio minute) and shows it with a `~` prefix.
- `POST /?language=xx&vad=1|0` with raw `audio/mpeg` (app default) or `audio/wav` body → `{ text, words }`. The body is streamed to Workers AI with its Content-Type. `language` is optional (auto-detect). `vad` defaults to `1` (silence trimming on); pass `vad=0` to disable. Empty body → 400 `{error:"Empty audio"}`; Workers AI failure → 502 `{error}` JSON.
- Rate limiting (approximate, per Cloudflare location): wrong-secret requests are limited to 30/min per client IP (`AUTH_FAILED_LIMITER`); transcriptions to 70/min keyed on a SHA-256 hash of the secret (`TRANSCRIBE_LIMITER`). Exceeded → 429 `{error}` with `Retry-After: 60`.

## Notes
- Pin npm dependencies to versions published at least 7 days ago.
- Workers Free allows 10 ms CPU per request. The Worker never reads or base64-encodes the audio: it passes the request body stream straight to Workers AI (`audio: { body, contentType }`), so CPU stays flat regardless of clip length.

## App architecture (app/)
- `Core/` services: `KeyboardHook` (WH_KEYBOARD_LL; chord down/up, Esc, capture mode), `DictationController` (state machine: hold / double-tap hands-free / toggle / Esc / max length), `Recorder` (NAudio WaveIn, 16 kHz mono WAV), `AudioEncoder` (WAV → 24 kbps MP3 via Windows Media Foundation for upload; falls back to WAV if the encoder is missing, e.g. Windows N), `WorkerClient`, `Paster` (clipboard snapshot → Ctrl+V via SendInput → restore), `CredentialStore` (Credential Manager target `Murmur/WorkerSecret`), `HistoryStore` (history.json), `AppSettings` (settings.json, auto-saves), `ThemeManager`, `StartupService` (HKCU Run).
- Data: `%LOCALAPPDATA%\Murmur` (settings.json, history.json, clips\, error.log).
- `Views/`: `MainWindow` (custom chrome; History, Settings, Onboarding pages), `OverlayWindow` (non-activating pill), `ShortcutDialog`, `ConfirmDialog`. `Themes/`: Light/Dark tokens, Controls, Icons.
- Injected keys (SendInput) are ignored by the hook, so the hotkey flow can only be tested with a real keyboard.
- Icons: regenerate with `python app/Assets/make_icon.py` (Pillow). Multi-size ICO 16-256, small sizes use thinner bars/wider gaps.
- Packages pinned: NAudio 2.2.1, H.NotifyIcon.Wpf 2.4.1, CommunityToolkit.Mvvm 8.4.0, Velopack 1.2.161 (the `vpk` CLI must use the same version). C# preview (partial properties).
- Updates: `UpdateService` checks GitHub releases at startup and then every 6h, downloads in background; `SetAutoApplyOnStartup(true)` applies on next launch, tray menu offers immediate restart. No-op when not installed (dev runs). Velopack installs to `%LOCALAPPDATA%\geobasinas.Murmur` — deliberately different from the `%LOCALAPPDATA%\Murmur` data folder so updates/uninstalls never touch settings/history.
