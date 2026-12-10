# Pip (pocket-pet): design notes

Why Pip is built the way it is, for anyone reading or changing the code.

## How it works

- **One state file per chat.** Each Claude Code chat runs the mod's hooks (`hooks/register.tsx`), which write `~/.claude/pocket-pet/chats/<session id>.json` and refresh a heartbeat in it every 20 s. The desktop window counts a chat as alive while its heartbeat is under 90 s old, and the file is removed when the chat ends.
  - **Why:** with one shared file, the last chat to write won, so a chat waiting for permission could be hidden by another one finishing.
- **The screen shows the most urgent chat**, in this order: permission, question, failed, compacting, working, thinking, done, idle.
- **One hand per chat.** The hand takes the colour the screen would show for that chat (teal idle, gold working, pink needs you, and so on), with a small motion: waiting pulses, working jiggles, done bounces. Faint neutral hands keep the robot balanced when fewer than two chats are open.
- **Clicking opens a chat.** Pip opens `claude://claude.ai/epitaxy/<CLAUDE_CODE_HOST_SESSION_ID>`, the Claude desktop app's own link for a chat (the app passes that variable to each chat), then raises the app window. A click on the screen opens the chat it shows; a click on a hand opens that hand's chat.
- **The window is C#, compiled on first run.** `overlay/pip.ps1` compiles `overlay/Pip.cs` (WPF) with Windows PowerShell's `Add-Type`, caches the result in `~/.claude/pocket-pet/cache/` by source hash, and runs it.
  - **Why:** an earlier PowerShell version recomputed the animation 30 times a second and used about 7% of one core and 164 MB. The C# engine uses about 1-4% and 125 MB, at 24 fps when busy and 15 fps when calm.
  - It draws without the GPU by default, which used less memory; `PIP_RENDER=gpu` switches to GPU drawing.
  - `Pip.cs` must stay C# 5 (the .NET Framework compiler built into Windows) and ASCII only (Windows PowerShell 5.1 reads BOM-less files as ANSI): no `$""`, `?.`, `nameof` or `=>` members, and non-ASCII characters as `\uXXXX` escapes.
- **Pip drags himself** rather than using the system window drag, because Windows can be set to show only an outline while dragging. The position is saved on release.
- **Staying on top.** Windows ranks always-on-top windows by which was activated last, so another one (the taskbar, a video player, another tool) could cover Pip. Every 2 s Pip takes the top back, without taking focus. He skips this while his menu, the colours window or the chat pills are open, or while he is being dragged.

## The pills

- The text under Pip, the Spotify controls and the hover chat list are dark glass pills like Pip's screen: tinted base, glow, scan lines, gloss and a bright rim. A chat's pill takes that chat's screen colour, so it needs no status dot.
- **Hovering Pip unpacks one pill per chat.**
  - With the text on, they unpack downward from the text pill, and only with 2 or more chats (with one, the text already says it).
  - With the text off, they unpack from under the feet.
  - Without room below on the screen, they stack above Pip's head with the shown chat nearest him. The text pill first slides up behind Pip, so the same chat never shows twice.
  - Unpacking downward, the Spotify pill slides down below them, and back up when they close.
  - Hovering the Spotify pill never opens them.
- **The arrow between the feet** tucks the text and Spotify pills away and brings them back (setting `pillsTucked`). While they're tucked, hovering shows nothing.
- **Idle text fades out** after a few seconds, and its row folds so the Spotify pill moves up. Hovering, or a chat needing attention, brings it back.

## Settings

Every extra is a toggle in Pip's right-click menu, saved in `~/.claude/pocket-pet/settings.json`.

- **On by default:** text, fade text when idle, work timer, chat pills on hover, seasonal hat (December), eyes follow the pointer and hop on hover, smooth screen changes.
- **Off by default:** helper mini-bots, Spotify controls, focus mode, chime, freeze when no chats are open, wander (an easter egg).
- **Look:** glass, or an optional pixel look.
- **Colours:** rim and feet, from presets, a HEX value or the Windows colour picker, with live preview and a reset to the original colours.

## States worth knowing

- **Compacting:** a hammer pounding a stack of papers, shown on `session.compact` (not for the `precompute` trigger).
- **Spotify controls:** the song comes from Spotify's window title; previous, play/pause and next go to Spotify's own window (`WM_APPCOMMAND`); the volume slider sets Spotify's own volume in the Windows mixer (`ISimpleAudioVolume`), not the system volume.

## Testing

- `PIP_DATA_DIR` points the window at a test folder of chat files and settings, so tests never touch your real ones. `PIP_DEBUG` rethrows start-up errors instead of only logging them to `pip-error.log`.
- `PIP_OPEN` opens a piece of UI by itself, so tests need no mouse:
  - `menu` and `menu-behaviour` open the right-click menu
  - `colors` opens the colours window
  - `rollout` opens the chat pills after 3 s; with `PIP_OPEN_CLOSE` also set, they open at 5 s and close at 10 s
  - `tuck` clicks the arrow twice, 4 s apart
- After every change to the hooks: `claude plugin validate .` and `claude plugin test .`

## Known limits

- Windows only: the window is WPF, compiled by Windows PowerShell 5.1.
- Opening a chat that isn't already in front of the app has had little testing.
