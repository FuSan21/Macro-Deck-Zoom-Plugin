# Remaining work

State on 2026-12-25: version 3 is feature complete on `feature/zoom-v3`. Every action was pressed in the real Zoom
7.2.5 (English, Windows 11), and the packed plugin ran in Macro Deck 3.1.2. It is not published.

Each task stands on its own. Read [AGENTS.md](../AGENTS.md) and [zoom-behavior.md](zoom-behavior.md) first. Tick a task
off here in the change that completes it.

Ask the maintainer before you: join, start, leave or press anything in a meeting; use the microphone, camera, screen or
mouse; pair with their Macro Deck; push, open a pull request, create a release or upload to the Store.

## 1. Before publishing

- [ ] **Live check of the last fixes.** Two independent reviews were done and their findings fixed. The fixes of the second one
  ("Fix the second review") only have unit tests: a share with every Zoom window hidden (floating controls and floating video) must stay
  a call with live microphone state, and a leave prompt left open for over a minute must still be answered.
- [ ] **Bring version 3 to `main`.** `main` holds version 2 for Macro Deck 2. The histories are unrelated, so GitHub cannot open
  a normal pull request. Options for the maintainer: keep v2 in a branch such as `v2` and merge v3 with
  `git merge --allow-unrelated-histories`, taking the v3 files; or make `feature/zoom-v3` the default branch. Never force-push.
  Done when `main` shows v3 and the v2 code is still reachable.
- [ ] **First CI run.** `.github/workflows/ci.yaml` has never run. It starts on a pull request or a push to `main`.
  Check that the tests and the conformance suite work on `windows-latest`, where Zoom is not installed.
- [ ] **Release workflow.** `release.yaml` calls the official `publish-plugin.yml@v1`, untested. By default it runs the tests on Linux,
  but this plugin and its tests only target Windows. Read the workflow's inputs and set what is needed.
- [ ] **Store listing.** The maintainer creates `com.fusan21.zoom` in the Creator Portal under the publisher FuSan21. The AI declaration
  there must match the manifest (`generatedAssets: true`, for the plugin icon). The badge in the README works only after that.
- [ ] **Store pictures.** Three slides at 1920x1080 exist outside this repository and wait for the maintainer's approval. Take new ones if
  the look of the buttons or the widget changes.
- [ ] **Guidelines.** Read the current Creator Guidelines, blocked packages and SDK policy again right before the release. The last check
  was against version 8.

## 2. Never tested live

The README says so for most of these. Test one, then update the README, or fix the code and add a test.

| Case | What to look at |
| --- | --- |
| Someone else records | `zoom_is_recording_on` must stay false and `stop` must press nothing. The guest needs a desktop client and the host's permission |
| Cloud recording | Needs a paid account. Check the button label, the tile text and the stop menu; the code expects `Record` with `Record options` and a tile flag that starts with `Recording` |
| The host ends the meeting for the user | `call-ended` once, with the duration. Zoom may keep a window open with a message |
| Waiting room, moved back to the waiting room | Must read as `idle`, without a `call-started` |
| Breakout rooms | Joining and leaving one must not end the call or restart its timer |
| Zoom in another language | Microphone, camera and emoji are found by accelerator, but states need English words. The issue `language-not-supported` should appear after 10 s |
| Participants panel as an ordinary participant with the button unpinned | The panel is recognized by an `Alt+I` button, which may be missing when only the host can invite |
| Asking the host for permission to record or share | The action should answer "Zoom shows a message about this" |
| Two meetings at once, swapped mouse buttons, Windows 10, Zoom running as administrator | Never tried |

## 3. Never tried in Macro Deck

- [ ] The events `call-started` and `call-ended` as automation triggers, with the `duration` value.
- [ ] Both issues in the integration list: minimize the meeting window with Windows for more than 5 s for `controls-hidden`.
- [ ] The packed plugin installed as a package instead of a development run, including update and uninstall.
- [ ] The widget in 2x1 and 2x2, and in the light theme.
- [ ] Macro Deck 3.1.0, the lowest version the manifest allows. Development used 3.1.2.
- [ ] A restart of Macro Deck during a meeting: the open deck may ask for the widget before the plugin has registered it.

## 4. Possible improvements

- **Faster reaction to joining.** Without a call Zoom is read every 3 s (`ZoomWatcher`), so buttons follow a join after up to 3 s. A cheap
  check for a visible meeting window every second would help.
- **More languages.** Needs the labels of each language, confirmed in the real client. Text matching is in `ZoomLabels`,
  `ZoomController*.cs`, `Actions/PaletteAction.cs` and `Actions/FeedbackAction.cs`.
- **Unknown recording state** when the plugin starts in the middle of a call in speaker view and Record is not on the toolbar. Opening the
  participants list for a moment would show the user's own row, which carries the recording flag.
- **Away and Be right back in speaker view.** Zoom's marker uses the same words for both, so they cannot be told apart there and the
  action refuses. The participants list could tell.
- **Unavailable look.** Only the button color changes. A faded icon would make it clearer.

## 5. How to test

- Unit tests need neither Zoom nor Macro Deck: `dotnet test -c Release`. `FakeZoom.cs` is the scripted Zoom.
- `macrodeck-plugin test --project src/FuSan21.ZoomPlugin` runs the real actions. Close every Zoom meeting first.
- `macrodeck-plugin run --artifact <package> --state-directory <folder>` runs the packed plugin in the real Macro Deck. The folder keeps
  the pairing, so the maintainer approves it only once. It holds a credential: never commit it.
- In a live test read first, then press. Use a meeting without other people, and never save names, meeting titles or chat text.
- Zoom's free plan ends meetings after 40 minutes and then enforces a waiting time of several minutes.
