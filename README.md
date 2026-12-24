# Codex Thread Meter

**Switch chats and see where your tokens went.** A Windows overlay for Codex in ChatGPT Desktop, with per-thread usage, cache reads, weekly quota and estimated subscription cost.

[简体中文](README.zh-CN.md) · [Download for Windows x64](https://github.com/JINHU-PACKET/codex-thread-meter/releases/latest) · [Build from source](#build-from-source)

<img src="demo-en.png" width="338" alt="Sample thread with 418,000 tokens, including 382,000 cached tokens and 3.25% of weekly quota attributed to this thread">

*Sample data rendered by the app. English and 简体中文 included.*

## Why does one chat show millions of tokens?

Each model call may reuse earlier context. In the example above, 382,000 of 418,000 tokens are cache reads. The meter separates fresh input, cached input and output so you can see what changed.

- **Follow the visible thread.** Switch chats while other jobs are running. Matching uses the visible document title and local thread index. If titles collide, choose a thread manually.
- **Find expensive threads.** Click **Chats** and sort by estimated weekly cost. Long-running threads can span several files. Thread Meter groups their segments by the original thread ID.
- **Keep your desktop clear.** Drag to reposition, collapse with **−**, or switch apps to hide. Bring ChatGPT back to restore the meter. Click **×** to quit.
- **Local processing.** No API key or telemetry. The meter calls [ccusage](https://github.com/ccusage/ccusage) in offline mode and reads local Codex metadata. Independent project, unaffiliated with OpenAI.

## Quick start

**[Download ThreadMeter.exe for Windows x64](https://github.com/JINHU-PACKET/codex-thread-meter/releases/latest/download/ThreadMeter.exe)** · [SHA-256](https://github.com/JINHU-PACKET/codex-thread-meter/releases/latest/download/SHA256SUMS.txt)

1. Save the single EXE and double-click it. No Node.js, npm, separate ccusage installation or admin rights required. Use Windows x64 with .NET Framework 4.8. The EXE is unsigned. Verify its SHA-256 or build from source.
2. Switch to a Codex chat in ChatGPT Desktop. Local usage refreshes every five seconds. Ordinary web chats without local Codex logs cannot be tracked.
3. Click the plan label beneath the weekly bar to choose **Auto**, **Plus $20**, **Pro $100** or **Pro $200**. This only changes the estimate.

The app includes [ccusage 20.1.4](https://github.com/ccusage/ccusage) for Windows x64 under its [MIT license](CCUSAGE-LICENSE.txt). On launch, the app checks the SHA-256 of the native helper in `%LOCALAPPDATA%\CodexThreadMeter\bin\20.1.4` and extracts it from the EXE if needed. No runtime download. To uninstall, exit via the tray, delete the EXE and remove the CodexThreadMeter cache folder if desired.

## How to read the estimate

The weekly percentage and reset time come from the latest available seven-day Codex limit event. The account percentage can include other devices and products. A missing record shows a waiting message. Five-hour limits are separate.

Weekly budget = monthly USD × 12 ÷ 52. At 39% usage on Pro $100, the estimate is $9.00. Thread shares use relative model, cache and output weights based on [OpenAI's rate card](https://help.openai.com/en/articles/12642688-chatgpt-rate-card-for-plus-pro-and-business). See [the calculation](Meter.cs).

These are allocations of a subscription fee. They cannot establish actual charges, API cost or official per-chat quota. All recorded account usage is distributed across this machine's visible logs, so activity elsewhere can inflate the estimates. The CLI filters by date, so the start is rounded to a nearby midnight using a time zone offset. Unknown models disable estimates. Unknown speed tiers use standard rates. Use a single account per log directory.

## Troubleshooting

- **No overlay?** Run the EXE again or double-click the tray icon to restore the existing window. It stays visible until you focus ChatGPT, then follows the app.
- **No match?** Click **Chats** and search by title or ID. A manual selection lasts until you switch chats or leave the app.
- **Language** follows Windows. Launch with `--en` or `--zh` to override it.
- **Privacy** Windows UI Automation reads the active ChatGPT document title. Local session logs may contain chat text. Never attach raw logs to issues. The plan preference is saved in `%LOCALAPPDATA%\CodexThreadMeter\plan.txt`.

## Build from source

Run `.\build.ps1` from PowerShell on Windows x64. The build requires Node.js and npm to fetch the pinned native package unless a verified ccusage.exe is already in dist. The script checks its hash, uses the .NET Framework compiler, runs synthetic thread matching, rollover and plan checks, then renders both demo screenshots. Output is `dist\ThreadMeter.exe`.

If you find a mismatch, open an issue with the Windows and ccusage versions, expected result and anonymized steps. A star helps other Windows users find the project.

[MIT](LICENSE)
