# Zoom Plugin for Macro Deck

Control Zoom meetings from [Macro Deck 3](https://macro-deck.app): microphone, camera, screen share, recording,
raised hand, chat, participants, reactions and leaving. Buttons show the real state of the meeting.

<a href="https://macro-deck.app/store/com.fusan21.zoom">
  <picture>
    <source media="(prefers-color-scheme: dark)" srcset="https://assets.macro-deck.app/branding/Open%20in%20the%20Macro%20Deck%20Store%20Badge%20Dark.png">
    <img alt="Open in the Macro Deck Store" src="https://assets.macro-deck.app/branding/Open%20in%20the%20Macro%20Deck%20Store%20Badge%20Light.png" height="56">
  </picture>
</a>

This is an independent plugin. It is not made, endorsed or supported by Zoom.

## Requirements

- Windows 10 or 11 (x64) and Macro Deck 3.1.0 or newer
- The Zoom Workplace desktop client, set to **English**. The plugin was developed with Zoom 7.2.5.

There is nothing to set up: no account, no API key, no Zoom app. Install the plugin and join a meeting.

## Actions

| Action | Options |
| --- | --- |
| Microphone | Toggle, Mute, Unmute |
| Camera | Toggle, Turn on, Turn off |
| Raise hand | Toggle, Raise, Lower |
| Share screen | Toggle, Stop sharing. Starting opens Zoom's own window, where you choose what to share |
| Record | Toggle, Start, Stop |
| Chat, Participants | Toggle, Open, Close |
| Send reaction | Clap, Thumbs up, Heart, Joy, Open mouth, Tada |
| Send animated reaction | Balloon, Rocket, Thumbs up, Joy, Tada, Heart. Your camera must be on |
| Feedback | Yes, No, Slow down, Speed up, Away, Be right back, each with Toggle, Turn on, Turn off |
| Leave meeting | Leave, Leave and let Zoom pick the host, or End for everyone (host only) |

Every action can drive a button's state and icon. Options that set a state are safe to press twice.

## Variables

| Variable | Value |
| --- | --- |
| `zoom_status` | `not_running`, `idle`, `in_call` or `controls_hidden` |
| `zoom_in_meeting` | true or false |
| `zoom_is_muted`, `zoom_is_video_on`, `zoom_is_hand_raised`, `zoom_is_sharing`, `zoom_is_recording_on` | true or false |
| `zoom_call_duration` | Seconds since you joined |

A value the plugin cannot read is *unavailable*, never false. The duration is unavailable if the plugin started
while you were already in the meeting.

## Events

**Meeting started** and **Meeting ended**. The second one carries `duration` in seconds when it is known.

## Widget

**Zoom call status** shows the meeting time and whether your microphone and camera are on.

## Good to know

- **Stopping a screen share moves your mouse.** Zoom accepts only a real click there. The plugin checks that Zoom's
  Stop share button is under the pointer, clicks once and puts the pointer back. It does not click while you hold a
  mouse button or a modifier key, or while another window covers the button. While Zoom's floating meeting controls are
  hidden, it cannot stop the share and says so.
- Zoom's reactions panel, and its More menu the first time, open for a moment when an action needs them.
- Zoom shows one feedback at a time, and feedback replaces a raised hand. Be right back also mutes your microphone and
  turns off your camera; turning it off does not turn them on again.
- If Windows minimizes the meeting window, Zoom hides its controls and the status is `controls_hidden`. Zoom's own
  minimize button is fine, because its small floating window keeps them.
- If you leave as the host while others stay, Zoom asks who the new host is. *Leave* lets you choose there; *Leave and let
  Zoom pick the host* accepts the person Zoom has selected.
- A paused recording counts as recording, so *Stop* still ends it.
- If the plugin starts while you are already in a meeting, some states can stay unavailable until Zoom shows them.

Not tested: cloud recording (only recording to this computer was), someone else recording, breakout rooms, waiting rooms,
the host ending the meeting for you, and Zoom in other languages.

## Privacy

The plugin reads the labels of Zoom's buttons and video tiles on this computer, through the Windows accessibility
interface. It looks through the tiles to find your own, and drops the labels of other people right away. Its only connection is to Macro Deck itself. Names, meeting titles and chat messages are not
stored, logged or sent to Macro Deck.

## Development

Requires the .NET 10 SDK and, for packing, `dotnet tool install --global MacroDeck.Plugin.Cli --version 3.1.2`.

```bash
dotnet build -c Release -warnaserror
dotnet test -c Release
macrodeck-plugin run --project src/FuSan21.ZoomPlugin
macrodeck-plugin build --source src/FuSan21.ZoomPlugin --output ./artifacts
```

`macrodeck-plugin test` runs the real actions, so close any Zoom meeting first. The button icons are built from
`assets/lucide` with `scripts/build-icon-pack.py`. Rules for changes are in [AGENTS.md](AGENTS.md).

## License

[MIT](LICENSE). The button icons are from [Lucide](https://lucide.dev) (ISC). All third-party licenses are in
[THIRD-PARTY-NOTICES](THIRD-PARTY-NOTICES). Zoom is a trademark of Zoom Communications, Inc.
