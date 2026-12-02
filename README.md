# HuntAlerts — private build

<img src="images/icon.png" width="96">

> ## ⚠️ Do not use this repository
> **This is a private-use fork. It is published only so I can install it on my own machines — do not use it, do not add it
> as a plugin repository, and do not report issues with it.**
>
> The upstream plugin is maintained by Asuna. Use that instead:
> `https://puni.sh/api/repository/asuna` — support lives in the `asuna-plugins` channel of the Puni.sh Discord
> (https://discord.gg/punishxiv).

Fork of HuntAlerts (upstream: https://projects.gamba.pro/Asuna/huntalerts), forked at 1.4.1.10 and merged with
upstream's `master` every day by a scheduled workflow, plus the changes listed under
[Changes in this fork](#changes-in-this-fork). The only functional addition is **customisable relay messages**.
Author of this build: PriestKos — the plugin and the idea are Asuna's, this is only a private carry-over of it.
Licence: AGPL-3.0-or-later, as upstream; this fork's changes are released under the same licence.

`/huntalerts` · Dalamud API 15 · .NET 10

> **No support will be provided. This software is to be used as is, without warranty of any kind.**

## What it does

Notifies you when hunt trains are starting soon and when S ranks are found, on NA/EU/OCE/JP worlds, from the same alert
feed the upstream plugin uses.

- **Chat alerts** — a clickable line per alert that opens the notification window (so does the optional toast).
- **Notification window** — details plus **Teleport** (Lifestream), **Flag on Map**, **Party Finder**, **Nav**, **Relay**.
- **Recent Hunts** — the last 50 alerts, kept across restarts. Clock times (history, notification, toast, kill line)
  use the Windows short-time format, so 12- or 24-hour follows your regional setting.
- **Navigation arrow** — points at the hunt you last opened while you are in its zone, or at a `<flag>` posted in
  Shout, Yell or Party.

### What it is not meant to do

- **It does not relay on its own.** A relay goes out only when you click **Relay** or pick a channel.
- **It does not move you.** Teleports and world changes are handed to Lifestream, only on click.
- **It does not report hunts.** The feed is receive-only.

### Changes in this fork

**Customisable relay messages** (the only functional change):

- Two message templates, one for hunt trains and one for S ranks, under *Notifications* in the settings window.
- Tokens are substituted literally, in one pass — anything else in the template is sent as written:

  | Token | Replaced with |
  |---|---|
  | `{world}` | Hunt world, e.g. `Sargatanas` |
  | `{zone}` | Starting zone, e.g. `Yak T'el` |
  | `{coords}` | Plain coordinates `(23.10, 23.50)`, empty when the alert has none |
  | `{loc}` | `<flag>` when *Relay location as a `<flag>` link* is on and the flag could be set, otherwise zone + coordinates |
  | `{inst}` | ` i2` etc. for an instance above 1 — or, when you are in that zone, for any instance other than yours |
  | `{type}` | `TRAIN` or `S Rank` |

- Defaults reproduce the previous output exactly:
  - Train: `{world} TRAIN: {loc}{inst}` → `Sargatanas TRAIN: Yak T'el (23.10, 23.50) i2`
  - S Rank: `S Rank {world}: {loc}{inst}` → `S Rank Sargatanas: <flag>`
- An empty template falls back to the default, and each field has a **Reset** button.
- Hovering the **Relay** button on a notification previews the exact line that will be sent.
- The 500-byte chat line cap and the `/echo` test mode are unchanged.

Fork-side fixes: relay clicks throttled to one per 3 s (sends 1 s apart), train alerts kept when their aetheryte has
no map marker, thread-safe admin broadcasts and connection log, out-of-range feed timestamps tolerated. The fork also adds
the offline tests and the build/release/sync workflows.

## Screenshots

Screenshots are mock-ups illustrating the UI, not captures from the live game.

| | |
|---|---|
| ![Recent hunts list](docs/screenshots/01-recent-hunts.png) | **Recent Hunts** (`/huntalerts`, Dalamud *Open Dalamud UI*): cached alert cards, **Clear**, title-bar settings/snooze. |
| ![Notification window](docs/screenshots/02-notification-window.png) | **Notification window** for a train: the alert text, **Teleport**, **Flag on Map**, **Party Finder**, **Nav**, **Relay** (+ channel picker), relay preview on hover. |
| ![Toast, nav arrow, chat](docs/screenshots/03-overlays-chat-toast-nav.png) | **Toast banner**, **navigation arrow** (distance label), and **chat alerts** (including S rank kill line when enabled). |
| ![General settings](docs/screenshots/04-settings-general.png) | **Settings** (`/huntalerts settings`): **General**, chat/relay templates, snooze, sounds, toast & arrow options; **What's New** window. |
| ![Filters & debug](docs/screenshots/05-settings-filters-debug-notice.png) | **Hunt Trains** / **Train Worlds**, **S Ranks** / **S Rank Worlds** (scope lists include *Current region only*), **Integrations**, **Connection**, **Debug** simulate, **Alerting Restored** notice. |

### Feature coverage (UI)

| Feature | Screenshot |
|---|---|
| `/huntalerts` → HuntAlerts History | 01 |
| `/huntalerts settings` / `s` → HuntAlerts config | 04, 05 |
| `/huntalerts debug` / `d` → Debug tab | 05 |
| Notification popup (HuntAlerts Notification) | 02 |
| Recent hunt card → opens notification | 01 → 02 |
| Snooze / wake (history title bar & General tab) | 01, 04 |
| Relay + one-off channel picker + `<flag>` templates | 02, 04 |
| Teleport / Flag on Map / Party Finder / Nav | 02 |
| Chat alerts & text colours | 03, 04 |
| Toast banner (duration, animation, position) | 03, 04 |
| Navigation arrow & chat flag pickup (Shout/Yell/Party) | 03, 04 |
| Hunt train groups, scope (incl. current region), Train Worlds | 05 |
| S ranks, kill notifications, scope, S Rank Worlds | 05 |
| Lifestream integration & Ctrl-click teleport | 05 |
| Socket connection status, reconnect, activity log | 05 |
| Debug: Simulate Hunt Message | 05 |
| What's New changelog | 04 |
| Alerting Restored notice (HuntAlerts - Notice) | 05 |
| Sidebar: Discord link | 04 |

Every user-facing window and slash command in the plugin is shown above. Non-UI behaviour (socket parsing, IPC, config file path) is described in text elsewhere in this README.

### Mock-up video

A short **mock-up walkthrough** (~15 s, H.264 1280×720) cross-fades through the same HTML UI scenes with a gold **Mock-up** banner, on-screen beat labels, and bottom captions — not captures from the live game.

![Mock-up walkthrough preview](docs/videos/mockup-walkthrough.gif)

[Download full walkthrough (MP4)](docs/videos/mockup-walkthrough.mp4)

## How it works

The plugin listens on a Socket.IO connection to the alert server upstream uses. Snoozed alerts are dropped; the rest
are filtered by expansion group and scope (enabled data centers and worlds, or current region, current data center,
current world or home world), separately for trains and S ranks. A world's data center and region come from the game's
world sheet; *Current region only* drops the alert when either region is unknown. With
*Suppress Duplicate Messages* on, a repeat train for the same group and world within 2 minutes is dropped.

A passing alert is stored in the history, raised as an IPC event, then shown as a chat line, a toast (when on) and a
sound; *Hide alerts while in a duty* keeps only the history entry. Relaying sends a `/s`, `/p`, `/l1`, `/cwl1`, … line
through the game's chat, holding `<flag>` when the flag link is enabled.

## Commands

| Command | Action |
|---|---|
| `/huntalerts` | Open the list of previous alerts |
| `/huntalerts settings` (or `s`) | Open the settings window |
| `/huntalerts debug` (or `d`) | Open the settings window on its debug page |

Dalamud's *Open* and *Settings* buttons for the plugin open the same two windows.

## Settings

Eight pages: Hunt Trains, Train Worlds, S Ranks, S Rank Worlds, General, Integrations, Connection, Debug.

- **Hunt Trains / S Ranks** — expansion groups and scope: all configured, current region, current data center, current
  world or home world (trains default to all configured worlds, S ranks to the current data center); S ranks add an on/off switch and kill notifications.
- **Train Worlds / S Rank Worlds** — data center and world ticks, used only with the *All configured* scope.
- **General** — duplicates, flag map on arrival, data center name, hide in duty, mute in cutscenes; chat channel and
  colours; relay channels per character (CWLS per region), region lock, echo test, `<flag>` relaying, the two templates;
  snooze (5 min to 2 hours); game sound or custom MP3 per alert type; toast; navigation arrow and chat flag pickup.
- **Integrations** — Lifestream and Ctrl-click chat links to teleport (needs Lifestream).
- **Connection** — status, **Reconnect**, last 50 events. **Debug** — inject a simulated alert.

Config file: `%APPDATA%\XIVLauncher\pluginConfigs\HuntAlerts.json`; the plugin's config folder holds
`HuntAlerts.History.json` and any custom `trainsound.mp3` / `sranksound.mp3`.

## Build

Requires the .NET 10 SDK and a Dalamud dev distrib at `%APPDATA%\XIVLauncher\addon\Hooks\dev` (or `DALAMUD_HOME`).
ECommons is a submodule:

```sh
git clone --recurse-submodules <this repo>
dotnet build HuntAlerts/HuntAlerts.csproj -c Release
```

Output: `HuntAlerts/bin/Release/HuntAlerts.dll` with its dependencies and `HuntAlerts.json`, plus
`HuntAlerts/bin/Release/HuntAlerts/latest.zip`.

Releases are published automatically on each push to `main` that changes the plugin (not docs-only paths): the csproj
version, or the next four-part number above the latest GitHub release when the csproj is not higher.
The daily upstream sync pushes with the workflow token, which cannot trigger workflows, so after merging it starts
Build itself and, when plugin files changed, Release (dispatched with `auto_release`, the same path as a push).

## Install (dev plugin)

1. `dotnet build HuntAlerts/HuntAlerts.csproj -c Debug`.
2. `/xlsettings` → Experimental → Dev Plugin Locations: add `HuntAlerts\bin\Debug\HuntAlerts.dll`.
3. `/xlplugins` → Dev Tools → enable **HuntAlerts**.

## Tests

An offline console harness compiles the pure files (relay templates, message formatting and parsing, arrow waypoint)
without Dalamud. CI runs it before every build and release.

```
dotnet run --project tests/HuntAlerts.Logic.Tests/HuntAlerts.Logic.Tests.csproj -c Release    # 949 checks
```

## Security

The plugin connects to `wss://huntalerts.pro:24845`, the upstream alert server, and only listens: it sends no
character or game data there. Settings, history and sounds stay local; relays go only to the channels you tick, on click.

## Limits

- Not reviewed or supported upstream; behaviour is taken from the code and off-game tests, not from a live client run
  of this fork.
- Templates are plain text: no markup, no conditional sections.
- The relay line is cut to 500 UTF-8 bytes, channel command included; linkshell relays are skipped off your home world.

## Layout

```
HuntAlerts/HuntAlerts.cs     entry point, commands, windows
HuntAlerts/HuntAlerts.json   manifest
HuntAlerts/Changelog.cs      What's New entries
HuntAlerts/Configuration/    settings and migration
HuntAlerts/Messaging/        socket, filters, parsing, chat flag pickup
HuntAlerts/Services/         history, snooze, IPC
HuntAlerts/Helpers/          relay, world data, map, sounds, arrow
HuntAlerts/Windows/          all windows
tests/HuntAlerts.Logic.Tests/  offline harness
ECommons/                    submodule
.github/workflows/           build, release, upstream sync
```

