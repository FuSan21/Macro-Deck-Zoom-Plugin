# Macro Deck Zoom Plugin

Control Zoom meetings from Macro Deck — mute, camera, screen share, participants, chat,
reactions and end — with **live state** on your buttons.

Your buttons reflect what Zoom is actually doing, including changes you make inside Zoom
itself. Zoom is never brought to the foreground and never takes focus.

## Requirements

- Macro Deck 2.15.0 or newer
- Zoom Workplace running on the same machine (developed against 7.1.5)

## Recommended Zoom settings

**Zoom → Settings → Display & Controls → Controls → Keep meeting controls visible**

Zoom's meeting toolbar hides itself after a few seconds, and while hidden its buttons lose
their labels, which is how the plugin identifies them. With this setting on, everything works
immediately in both the full meeting window and the small floating window.

Without it, the plugin still works — but only after the toolbar has appeared at least once
per meeting, which means moving your mouse over the Zoom window. After that the plugin
remembers the controls and no longer needs the toolbar.

## What works where

Zoom shows either the full meeting window or a small floating window, and renders a different
set of controls in each.

| | Full window | Floating window | Minimised |
|---|---|---|---|
| Mute, Camera, Share | ✅ | ✅ | ❌ |
| Participants, Chat, Reactions, End | ✅ | ❌ | ❌ |
| Live state | ✅ | ✅ | ❌ |

**Zoom cannot be read or controlled while its window is minimised.** Zoom discards its
accessibility information entirely at that point. Use the small floating window instead of
minimising — it keeps mute, camera and share fully working.

### Unpinned buttons

Zoom's toolbar is configurable. Microphone, camera and end/leave are always present, but
participants, chat, reactions, share and recording can each be removed into Zoom's **More**
panel.

The plugin handles both. For every one of those it looks on the toolbar first and, if the
control is not there, opens the **More** panel and activates it from inside — so they work
pinned or unpinned.

Two things worth knowing about unpinned controls:

- **Zoom keeps only one unpinned control on the toolbar at a time.** After you use one it
  appears alongside the pinned buttons for the rest of the session, but using a second one
  puts the first back in the panel. The plugin does not assume a promoted button is still
  there; it re-checks every time and falls back to the panel when it is gone.
- **A control that is currently active is always shown**, so a recording started through the
  panel can be stopped straight from the toolbar.

One caveat: toolbar buttons are matched on the keyboard accelerator in their label, which does
not change with language, whereas entries in the **More** panel carry no accelerator and have
to be matched on their visible name. Reaching an *unpinned* control is therefore English-only —
pin the button, or use the keyboard shortcut fallback, if Zoom runs in another language.

### Stopping a screen share

Starting a share works normally. **Stopping one needs the keyboard shortcut fallback below.**

While sharing, Zoom replaces the meeting window with a floating overlay whose "Stop share"
button advertises the standard automation patterns but does not implement them — invoking it
fails outright. The plugin does not fall back to synthesising a mouse click, because a click
lands on whatever window is above Zoom: with a full-screen application in front, it would be
delivered to that application instead, silently doing something unintended somewhere else.

So enable the shortcut fallback if you want a deck button that both starts and stops a share.
`zoom_is_sharing` stays accurate throughout either way.

### Keyboard shortcut fallback

The configuration has an optional **Fall back to keyboard shortcuts** switch. When a control
cannot be reached — because Zoom is minimised, or because the action does not exist in the
floating window — the plugin sends Zoom's keyboard shortcut instead.

This only reaches Zoom if you have also ticked **Enable Global Shortcut** for that shortcut in
Zoom's own keyboard settings, which is off by default. It is also fire-and-forget: the plugin
cannot observe whether it worked, so state may briefly disagree until Zoom is visible again.

## Actions

| Action | Bindable variable | Floating window | If unpinned |
|---|---|---|---|
| Toggle Mute | `zoom_is_muted` | ✅ | always pinned |
| Toggle Camera | `zoom_is_video_on` | ✅ | always pinned |
| End Meeting | | — | always pinned |
| Share Screen | `zoom_is_sharing` | ✅ | via **More** (stopping needs the shortcut) |
| Toggle Recording | `zoom_is_recording` | — | via **More** |
| Toggle Participants | | — | via **More** |
| Toggle Chat | | — | via **More** |
| Open Reactions | | — | via **More** |

`End Meeting` opens Zoom's confirmation prompt rather than leaving immediately, and
`Open Reactions` opens the reactions panel rather than sending a specific reaction.

## Variables

`zoom_in_meeting`, `zoom_is_muted`, `zoom_is_video_on`, `zoom_is_recording`, `zoom_is_sharing`,
`zoom_obscured`

`zoom_obscured` is true when a meeting is running but Zoom is minimised, so its state cannot
be read. It lets a button show "unknown" rather than a stale value.

Polled every 750 ms during a meeting and every 3 seconds otherwise.

### Shared meeting variables

While a Zoom meeting is visible the plugin also writes a platform-neutral set, so one button
layout can serve Zoom, Teams and Google Meet:

`meeting_platform` (`zoom`), `meeting_in_meeting`, `meeting_is_muted`, `meeting_camera_on`

These are only written while state is actually observable, and are only cleared if Zoom is the
platform currently holding them — so leaving a Zoom meeting will not stomp on a Teams call.

## Events

**Zoom meeting state changed** — fires when a tracked field changes, with the field name as the
event parameter (`in_meeting`, `is_muted`, `is_video_on`, `is_recording`, `is_sharing`,
`obscured`).

## Turning it off

The configuration has an **Enable Zoom integration** switch. Turning it off stops the watcher
and clears the variables. The toolbar icon is full colour while enabled and grey while off.

## How it works

Zoom exposes no stable automation ids — the ids it reports change with every window instance —
so controls are found by matching the keyboard accelerator that Zoom embeds in each button's
label (`Alt+A`, `Alt+V`, `Alt+S`, …). That token is identical in the full and floating windows
and does not change with the display language, unlike the visible words.

State is read from the toolbar buttons' own labels. A button always describes *you*, whereas
every participant has a video tile carrying their own state — and the tile Zoom renders first
belongs to whoever is currently speaking, not to you.
