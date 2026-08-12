# Macro Deck Zoom Plugin

Control Zoom meetings from Macro Deck — mute, camera, screen share, recording, participants,
chat, reactions, non-verbal feedback and leave — with **live state** on your buttons.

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

Without it the plugin still works, but only once the toolbar has been on screen — which means
moving the mouse over the Zoom window at least once.

## What works where

Zoom shows either the full meeting window or a small floating window. The controls the plugin
drives live on the meeting toolbar, and Zoom **hides** that toolbar when you switch to the
floating view rather than destroying it — it stays fully drivable while hidden. So the same
actions work in both views.

| | Full window | Floating window | Minimised |
|---|---|---|---|
| Every action | ✅ | ✅ | ❌ |
| Live state | ✅ | ✅ | ❌ |

**Zoom cannot be read or controlled while its window is minimised.** Zoom discards its
accessibility information entirely at that point. Use the small floating window instead of
minimising.

### Unpinned buttons

Zoom's toolbar is configurable. Microphone, camera and end/leave are always present, but
participants, chat, reactions, share and recording can each be moved into Zoom's **More**
panel.

The plugin handles both. It looks on the toolbar first and, if the control is not there,
activates the entry inside the **More** panel directly — without opening the panel. Zoom keeps
that panel's contents in the automation tree whether or not it is on screen, and opening it
first turned out to be actively harmful: it took the keyboard focus and stopped Zoom's own
follow-up windows (the share picker, for one) from appearing.

Two things worth knowing about unpinned controls:

- **Zoom keeps only one unpinned control on the toolbar at a time.** After you use one it sits
  alongside the pinned buttons for the rest of the session, but using a second one puts the
  first back in the panel. The plugin re-checks every time rather than assuming a promoted
  button is still there.
- **A control that is currently active is always shown**, so a recording started through the
  panel is normally back on the toolbar to be stopped. Not while you are sharing, though — the
  share overlay takes the meeting window's place and the promoted button goes with it, so the
  plugin falls back to the panel in both directions.

One caveat: toolbar buttons are matched on the keyboard accelerator in their label, which does
not change with language, whereas entries in the **More** panel carry no accelerator and have
to be matched on their visible name. Reaching an *unpinned* control is therefore English-only —
pin the button, or use the keyboard shortcut fallback, if Zoom runs in another language.

### Stopping a screen share

Starting a share works like any other control. Stopping one does not.

While sharing, Zoom replaces the meeting window with a floating overlay, and **nothing on that
overlay accepts programmatic activation** — Invoke and the legacy default action both fail on
every control it exposes, its "Share option" split button included. A sweep of every window
Zoom owns, visible or not, turned up exactly one element that can stop a share, and a real
mouse click is the only thing it answers to.

So this one action synthesises a click, and only this one. The cursor is put back where it was
afterwards. Everything else in the plugin refuses to click, because a click lands on whatever
window is above Zoom: with a full-screen application in front it would be delivered there
instead, silently doing something unintended somewhere else.

### Keyboard shortcut fallback

The configuration has an optional **Fall back to keyboard shortcuts** switch. When a control
cannot be reached — because Zoom is minimised, for instance — the plugin sends Zoom's keyboard
shortcut instead.

This only reaches Zoom if you have also ticked **Enable Global Shortcut** for that shortcut in
Zoom's own keyboard settings, which is off by default. It is also fire-and-forget: the plugin
cannot observe whether it worked, so state may briefly disagree until Zoom is visible again.

## Actions

| Action | Configurable | Bindable variable | If unpinned |
|---|---|---|---|
| Toggle Mute | | `zoom_is_muted` | always pinned |
| Toggle Camera | | `zoom_is_video_on` | always pinned |
| End Meeting | leave / end for all | | always pinned |
| Share Screen | | `zoom_is_sharing` | via **More** |
| Toggle Recording | | `zoom_is_recording` | via **More** |
| Toggle Participants | | | via **More** |
| Toggle Chat | | | via **More** |
| Send Reaction | which emoji | | via **More** |
| Send Animated Reaction | which effect | | via **More** |
| Toggle Feedback | which state | | via **More** |

**End Meeting** answers Zoom's confirmation for you. Zoom never leaves a meeting on a single
press — it asks first — so the action presses End and then answers the prompt with whichever
you configured. "End meeting for all" only exists for the host; if you are a participant and
ask for it, the prompt is left open for you to answer by hand rather than quietly leaving
instead.

**Toggle Recording** takes two steps in the stop direction. Zoom relabels the button while
recording, drops its accelerator, and opens a Pause/Stop menu instead of stopping, so the
plugin presses through that menu and then confirms the recording indicator has actually gone —
Zoom will accept the stop and keep recording otherwise. The button is reached on the toolbar or
in the **More** panel, so an unpinned Record stops as readily as it starts.

**Send Reaction** covers the six emoji (Clap, Thumbs up, Heart, Joy, Open mouth, Tada), matched
on their accelerators. **Send Animated Reaction** covers the "Send with effect" row (Balloon,
Rocket, Thumbs up, Joy, Tada, Heart) — Zoom only plays these with the camera on.

**Toggle Feedback** covers Yes, No, Slow down, Speed up, Raise hand, I'm away and Be right back.
These are states rather than one-shots, and pressing the same button again clears the state.
Clearing goes through the chip Zoom floats over the meeting window while a state is on, so it
never opens the reactions palette; setting has to open it, because that chip does not exist
until something is active.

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

Zoom ships no native UI Automation provider for its meeting surfaces. Everything arrives
through the system's MSAA-to-UIA proxy, which means a control is only drivable if Zoom
implemented the old `accDoDefaultAction` behind it — and it mostly did not. The meeting toolbar
is the exception, and it is the surface this plugin drives.

Zoom exposes no stable automation ids either — the ids it reports change with every window
instance — so controls are found by matching the keyboard accelerator that Zoom embeds in each
button's label (`Alt+A`, `Alt+V`, `Alt+S`, …). That token is identical in the full and floating
windows and does not change with the display language, unlike the visible words. A few
surfaces expose no accelerator at all (the recording menu, the leave prompt, the reactions
palette's feedback entries); those are matched on their visible names and are English-only.

Mute and camera state is read from the toolbar buttons' own labels. A button always describes
*you*, whereas every participant has a video tile carrying their own state — and the tile Zoom
renders first belongs to whoever is currently speaking, not to you.

Recording has no button label to read, so it is detected by the presence of a marker, searched
fresh every poll. Zoom's provider will happily answer property reads on an element it has
already destroyed, so anything whose *presence* carries meaning can never be cached.

The marker read is the one on your own video tile — part of the tile's accessible description,
never drawn on screen, exposed for screen readers only. Zoom's visible recording indicators are
toolbar decorations and vanish from the tree entirely while the toolbar is auto-hiding, whereas
the tile description does not, which is what keeps recording readable without **Keep meeting
controls visible**. It is also the only marker that distinguishes *your* recording from someone
else's: Zoom puts a notice on your toolbar when another participant starts recording, so a
toolbar indicator would report a recording you cannot stop.
