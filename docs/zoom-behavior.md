# How Zoom behaves

Observed with Zoom Workplace 7.2.5.51704 on Windows 11, English client, free account, on 2026-12-25. None of it is documented by Zoom, so
an update can change it. The code relies on these facts; check them first when something stops working.

## Windows

| Window class | Meaning |
| --- | --- |
| `ConfMultiTabContentWndClass` | Meeting window. Zoom keeps hidden ones ready before any meeting, so existence proves nothing |
| `ZPControlPanelClass` | Toolbar. Readable and pressable while auto-hidden and behind the floating view |
| `ZPFloatVideoWndClass` | Floating view, shown when Zoom's own minimize button is used |
| `ZPFloatToolbarClass` | Sharing toolbar: does not exist before the first share, visible while sharing, hidden afterwards. The user can hide it during a share |
| `ZoomAnnoWindowWndClass` | Visible for the whole share, also with the floating controls hidden |
| `ZGridMultiLevelPopupWndClass` | More. Built when first opened in a meeting; afterwards its entries work while it is hidden |
| `ZPReactionWndClass` | Reactions palette, exists only while open |
| `ZPReactionAwarenessWndClass` | Marker for the user's raised hand or feedback. Can be lost after the floating view |
| `RecordInProgressMenu` | Pause, resume and stop recording |
| `zLeaveWndClass` | Leave prompt, then the list of new hosts |
| `ZPShareEntranceClass` | Share picker |
| `zChangeNameWndClass` | Messages and questions, for example that the host must allow recording |
| `ZConfChatPopupContainerWndClass`, `ZPlistPopupContainerWndClass` | Chat and participants when popped out |

The meeting runs in its own `Zoom` process, which exits when the meeting ends. Another one is prepared at once.

## Labels

- Accelerators are the stable part: `Alt+A` microphone, `Alt+V` camera, `Alt+Q` leave, `Alt+S` share, `Alt+R` record, `Alt+H` chat,
  `Alt+U` participants, `Ctrl+Shift+Y` reactions, `Alt+Shift+4` to `9` emoji.
- States are English words: `currently muted`, `Start my video`, `Chat, open panel` (closed) and `Chat, close panel` (open).
- While recording, `Record to this computer (Alt+R)` becomes `Record`, without the accelerator.
- Without audio the microphone button is `Join audio`.
- An unpinned button appears on the toolbar after it was used, in one shared place. The next one replaces it.
- While the leave prompt is open the toolbar has no labels.

## The user's own state

- Video tiles describe people: `Video content <name>(Host, me), Computer audio muted,Video off,Hand raised`. The user's own tile has `me)`,
  `(Me)` as a participant, or `(Host, me, Participant ID: n)` without audio. Flags: `Hand raised`, `Screen sharing`, `Recording locally`,
  `Feedback: yes`, `Be right back`, `Reaction: x`.
- In speaker view with other people only the person shown has a tile. In gallery view all tiles are panes inside the meeting window.
- A paused recording is missing from the tile, and nothing shows it once the Record button has left the toolbar.
- Raised hand and feedback replace each other. Be right back also mutes and stops the video, and turning it off does not undo that.

## Pressing

- `DoDefaultAction` of the legacy pattern works on toolbar, More, palette and menus. Some dialogs only accept `Invoke`. Settings pages and the
  Host tools pages accept neither.
- Refusals arrive as `InvalidOperationException`, not `COMException`.
- Zoom ignores a press or click that directly follows another one. 0.25 s apart worked; the plugin waits 0.4 s.
- Presses do not take the focus as long as `AutoSetFocus` is off.
- The sharing toolbar accepts nothing but a real mouse click.
- Escape posted to the window closes the palette, More and the recording menu. The React button does not close the palette while the toolbar is hidden.
- Minimizing with Windows leaves only `More meeting controls`: nothing can be read or pressed.
- A host who leaves while others stay must name a new host first (`Assign and leave`).
