# Pip, a desktop robot for Claude Code

Pip is a small glass-screen robot that floats on your Windows desktop and shows what Claude Code is doing in each of your chats: thinking, working (with a picture per tool), compacting, waiting for your OK, asking a question, done or failed.

![Pip's states, from needing your OK to napping, and the chat pills](docs/pip.png)

**Windows only.** Pip's window uses Windows Presentation Foundation, compiled by Windows PowerShell, which comes with Windows 10 and 11. On macOS and Linux the mod installs but no robot appears.

## Install

At the prompt of a Claude Code terminal session:

```
/plugin install pocket-pet --marketplace SaintMagic/pocket-pet
```

Answer `y` to add the marketplace, then pick a scope (user scope, the first, makes Pip appear in every session).

From a shell:

```
claude plugin install pocket-pet --marketplace SaintMagic/pocket-pet
```

In the Claude desktop app, where `/plugin` does not run: click **+** next to the prompt box, then **Plugins**, **Add marketplace** with `SaintMagic/pocket-pet`, then **Add plugin**.

Pip appears at the bottom-right of your screen when a session starts. The first start takes a few seconds while Windows compiles him; after that he starts at once.

## What Pip does

- **His screen shows your most urgent chat:** needs your OK, then a question, failed, compacting, working, thinking, done, idle.
- **One floating hand per chat,** in that chat's colour. A hand leaves when its chat ends.
- **Click to jump to a chat:** click the screen to open the chat it shows, or a hand to open that hand's chat (in the Claude desktop app).
- **Hover for the chat pills:** one glass pill per open chat, with its status and how long it has been working. Click a pill to open that chat.
- **The arrow between his feet** tucks the pills under him away, and brings them back.
- **Drag** him anywhere; **Ctrl + scroll** resizes him.

## Settings

Right-click Pip for:

- **Size**
- **Look:** glass, or a pixel look
- **Colours:** the rim and feet, from presets, a HEX value or the Windows colour picker
- **Show:**
  - the text under Pip
  - fading it when idle
  - a work timer
  - chat pills on hover
  - mini-bots while helpers (subagents) run
  - a seasonal hat
  - Spotify controls: the song, previous/play/next and Spotify's own volume
- **Behaviour:**
  - eyes that follow your pointer
  - smooth screen changes
  - focus mode: only what needs you
  - a chime when Claude needs you
  - freezing when no chats are open
  - wandering (an easter egg)
- **Hide for 30 minutes**, or **Close**

Settings are kept in `~/.claude/pocket-pet/settings.json`.

## Commands

- `/pip` brings Pip back after you closed him.
- `/pip-panel` opens a side panel with Pip's stats, Feed and Pat buttons, and size buttons.

## How it works

Each chat's hooks (`hooks/register.tsx`) write a small status file to `~/.claude/pocket-pet/chats/`, and `overlay/pip.ps1` runs the window (`overlay/Pip.cs`), which reads those files. Nothing leaves your computer. See [DECISIONS.md](DECISIONS.md) for the design notes and how to test changes.

## License

MIT, see [LICENSE](LICENSE).
