import { atom, read, update } from 'claude-code'
import type { EngineInterface, Register } from 'claude-code'

import type { Mood, PetMood, PetStats } from '../types'

const PANE = 'pocket-pet'
const TITLE = 'Pip'
const SLEEP_AFTER_MS = 10 * 60 * 1000
const SHORT_MOOD_MS = 8 * 1000
const HEARTBEAT_MS = 20 * 1000
const BUSY: readonly Mood[] = ['thinking', 'working', 'compacting']

const mood = atom({ plugin: 'pocket-pet', key: 'mood' } as const, {
  kind: 'idle',
  detail: '',
  since: 0,
} as PetMood)
const size = atom({ plugin: 'pocket-pet', key: 'size' } as const, 1)
const busySince = atom({ plugin: 'pocket-pet', key: 'busySince' } as const, 0)
const helpers = atom({ plugin: 'pocket-pet', key: 'helpers' } as const, 0)
const beat = atom({ plugin: 'pocket-pet', key: 'beat' } as const, 0)
const frame = atom({ plugin: 'pocket-pet', key: 'frame' } as const, 0)
const stats = atom({ plugin: 'pocket-pet', key: 'stats' } as const, {
  tasksDone: 0,
  snacks: 0,
  pats: 0,
} as PetStats)

// Two frames per mood; the timer flips between them.
const FACES: Record<Mood, [string, string]> = {
  idle: ['( •‿• )', '( -‿- )'],
  thinking: ['( •_• ) .', '( •_• ) ..'],
  working: ['ᕦ( •_• )ᕤ', 'ᕦ( •̀_• )ᕤ'],
  compacting: ['( •_•)ノ▤', '( •_•)ノ▥'],
  waiting: ['( •ᴗ• )!', '( •ᴗ• ) !'],
  question: ['( •ᴗ• )?', '( •ᴗ• ) ?'],
  happy: ['\\( ^‿^ )/', '( ^‿^ )'],
  oops: ['( ×_× )', '( ×_× );'],
  sleepy: ['( -_- ) z', '( -_- ) zZ'],
}

const LINES: Record<Mood, string> = {
  idle: 'Hanging out.',
  thinking: 'Thinking it over…',
  working: 'Busy!',
  compacting: 'Tidying up the conversation…',
  waiting: 'Needs your OK.',
  question: 'Claude has a question for you.',
  happy: 'Done! That went well.',
  oops: 'Ouch, something failed.',
  sleepy: 'Napping. Wake me with a task.',
}

const COLORS: Record<Mood, string> = {
  idle: 'cyan',
  thinking: 'blue',
  working: 'yellow',
  compacting: 'yellow',
  waiting: 'magenta',
  question: 'blue',
  happy: 'green',
  oops: 'red',
  sleepy: 'gray',
}

async function dataDir($: EngineInterface) {
  const home = (await $.env.get('USERPROFILE')) ?? (await $.env.get('HOME')) ?? ''
  return `${home}/.claude/pocket-pet`
}

// The floating desktop Pip (overlay/pip.ps1) reads one file per chat.
async function chatFile($: EngineInterface) {
  return `${await dataDir($)}/chats/${await $.session.id()}.json`
}

// Pip's size, shared with the desktop window (which also changes it from its
// own right-click menu and with Ctrl + scroll).
const SIZES = [
  { key: 'small', label: 'Small', size: 0.75 },
  { key: 'medium', label: 'Medium', size: 1 },
  { key: 'large', label: 'Large', size: 1.35 },
  { key: 'huge', label: 'Huge', size: 1.75 },
] as const

async function sizeFile($: EngineInterface) {
  return `${await dataDir($)}/settings.json`
}

async function readSize($: EngineInterface): Promise<number> {
  try {
    const text = String(await $.fs.read(await sizeFile($)))
    const size = Number(JSON.parse(text.replace(/^﻿/, '')).size)
    return Number.isFinite(size) && size > 0 ? size : 1
  } catch {
    return 1
  }
}

async function setSize($: EngineInterface, value: number) {
  await update($, size, () => value)
  await $.fs.write(await sizeFile($), JSON.stringify({ size: value }))
}

async function publish($: EngineInterface) {
  const m = await read($, mood)
  const now = await $.clock.now()
  await update($, beat, () => now)
  const body = {
    id: await $.session.id(),
    // The app's id for this chat: Pip opens the chat with it when clicked.
    hostId: (await $.env.get('CLAUDE_CODE_HOST_SESSION_ID')) ?? '',
    // Shown when the app has no title for the chat (a terminal session).
    folder: (await $.session.cwd()).split(/[\\/]/).filter(Boolean).pop() ?? '',
    kind: m.kind,
    tool: m.kind === 'working' ? m.detail : '',
    line: lineFor(m),
    updated: m.since,
    heartbeat: now,
    busySince: await read($, busySince),
    helpers: await read($, helpers),
    stats: await read($, stats),
  }
  try {
    await $.fs.write(await chatFile($), JSON.stringify(body))
  } catch {
    // The desktop Pip is optional; the panel still works without it.
  }
}

async function launchDesktopPip($: EngineInterface) {
  const script = `${$.plugin.root}/overlay/pip.ps1`.replaceAll('/', '\\').replaceAll("'", "''")
  try {
    // Start-Process detaches the window, so it outlives reloads; the script
    // itself exits at once if a Pip is already on screen.
    await $.process.run([
      'powershell.exe',
      '-NoProfile',
      '-Command',
      `Start-Process powershell.exe -WindowStyle Hidden -ArgumentList '-NoProfile','-STA','-ExecutionPolicy','Bypass','-File','"${script}"'`,
    ])
    return true
  } catch {
    return false
  }
}

async function setMood($: EngineInterface, kind: Mood, detail: string) {
  const since = await $.clock.now()
  const isBusy = BUSY.includes(kind)
  // The work timer runs from the start of a stretch of work to its end.
  await update($, busySince, was => (isBusy ? was || since : 0))
  await update($, mood, () => ({ kind, detail, since }))
  await publish($)
}

async function addStat($: EngineInterface, field: keyof PetStats) {
  const current = await read($, stats)
  const next = { ...current, [field]: current[field] + 1 }
  await update($, stats, () => next)
  await $.store.set('stats', next)
}

async function tick($: EngineInterface) {
  await update($, frame, f => (f + 1) % 2)
  const saved = await readSize($) // The desktop window may have changed it.
  if (saved !== (await read($, size))) await update($, size, () => saved)
  const now = await $.clock.now()
  if (now - (await read($, beat)) > HEARTBEAT_MS) await publish($) // Still here.
  const m = await read($, mood)
  const age = now - m.since
  if ((m.kind === 'happy' || m.kind === 'oops') && age > SHORT_MOOD_MS) {
    await setMood($, 'idle', '')
  } else if (m.kind === 'idle' && age > SLEEP_AFTER_MS) {
    await setMood($, 'sleepy', '')
  }
}

async function openPane($: EngineInterface) {
  return $.ui.open({ id: PANE, title: TITLE })
}

function lineFor(m: PetMood): string {
  if (m.kind === 'working' && m.detail) return `Using ${m.detail}…`
  if (m.kind === 'happy' && m.detail === 'snack') return 'Yum! Thank you.'
  if (m.kind === 'happy' && m.detail === 'pat') return 'Purr…'
  if (m.kind === 'oops' && m.detail) return `Ouch, ${m.detail} failed.`
  return LINES[m.kind]
}

export const register: Register = on => {
  on('session.start', async ($, e, next) => {
    const saved = (await $.store.get('stats')) as PetStats | undefined
    if (saved) {
      await update($, stats, () => saved)
    }
    await setMood($, 'idle', '')
    await $.command.register({
      name: 'pip',
      description: 'Bring back Pip, your floating desktop pet',
    })
    await $.command.register({
      name: 'pip-panel',
      description: 'Show Pip in a side panel: stats, Feed/Pat, and its desktop size',
    })
    void launchDesktopPip($).catch(() => undefined)
    $.clock.every(900, () => void tick($).catch(() => undefined))

    return next(e)
  })

  on('command.run', { command: 'pip' }, async $ => {
    await publish($)
    const isLaunched = await launchDesktopPip($)

    return {
      text: isLaunched
        ? 'Pip is on your desktop (bottom-right unless you moved it).'
        : 'Pip could not start its desktop window.',
    }
  })

  on('command.run', { command: 'pip-panel' }, async $ => {
    const { isPlaced } = await openPane($)

    return {
      text: isPlaced
        ? 'Pip is in the side panel.'
        : 'Pip could not get a side panel here (the app did not place it).',
    }
  })

  on('session.state', async ($, e, next) => {
    const current = await read($, mood)
    // A question card (AskUserQuestion) also makes the session wait: keep the
    // question face for it, and the approval face for permission prompts.
    const isAsking = current.kind === 'question' && current.detail === 'ask'
    if (e.status === 'waiting') {
      if (e.waitingFor === 'permission prompt' || !isAsking) {
        await setMood($, 'waiting', '')
      }
    } else if (e.status === 'busy' && current.kind !== 'working' && !isAsking) {
      await setMood($, 'thinking', '')
    } else if (
      e.status === 'idle' &&
      (BUSY.includes(current.kind) || current.kind === 'waiting')
    ) {
      await setMood($, 'idle', '')
    }

    return next(e)
  })

  on('tool.call', async ($, e, next) => {
    if (e.tool === 'AskUserQuestion') {
      await setMood($, 'question', 'ask')
      const asked = await next(e)
      await setMood($, 'thinking', '')
      return asked
    }
    const isHelper = e.tool === 'Agent' || e.tool === 'Task'
    if (isHelper) await update($, helpers, n => n + 1)
    await setMood($, 'working', e.tool)
    let ran
    try {
      ran = await next(e)
    } finally {
      if (isHelper) await update($, helpers, n => Math.max(0, n - 1))
    }
    const hasFailed = ran.deny === undefined && ran.isError === true
    await setMood($, hasFailed ? 'oops' : 'thinking', hasFailed ? e.tool : '')

    return ran
  }).catch(($, e, next) => next(e)) // Pip's own failure must never block a tool.

  // Compacting: Pip pounds the conversation into a smaller stack.
  on('session.compact', async ($, e, next) => {
    if (e.trigger === 'precompute' || e.agentId !== undefined) return next(e)
    await setMood($, 'compacting', '')
    try {
      return await next(e)
    } finally {
      await setMood($, 'thinking', '')
    }
  }).catch(($, e, next) => next(e)) // Never block compaction.

  // The chat is gone: its hand leaves Pip.
  on('session.end', async ($, e, next) => {
    try {
      await $.fs.remove(await chatFile($))
    } catch {
      // Already gone, or never written.
    }
    return next(e)
  })

  on('turn.complete', async ($, e, next) => {
    if (e.agentId !== undefined) {
      return next(e) // A subagent finishing is not the task finishing.
    }
    if (e.reason === 'answer') {
      await addStat($, 'tasksDone')
      // A reply that ends with a question is waiting on the person.
      const endsWithQuestion = e.answer.trimEnd().endsWith('?')
      await setMood($, endsWithQuestion ? 'question' : 'happy', '')
    } else if (e.reason === 'error' || e.reason === 'refusal') {
      await setMood($, 'oops', '')
    } else {
      await setMood($, 'idle', '')
    }

    return next(e)
  })

  on('ui.render', { component: 'Pane', requestId: PANE }, async ($, e) => {
    const { Box, Text, Button } = $.ui.resolve(e)
    const m = await read($, mood)
    const f = await read($, frame)
    const s = await read($, stats)
    const current = await read($, size)

    return (
      <Box flexDirection="column" paddingX={1}>
        <Text bold color={COLORS[m.kind]}>
          {FACES[m.kind][f % 2]}
        </Text>
        <Text>{lineFor(m)}</Text>
        <Text dimColor>
          Tasks done: {s.tasksDone} · Snacks: {s.snacks} · Pats: {s.pats}
        </Text>
        <Box>
          <Button
            key="feed"
            label="Feed"
            onPress={async () => {
              await addStat($, 'snacks')
              await setMood($, 'happy', 'snack')
            }}
          />
          <Button
            key="pat"
            label="Pat"
            onPress={async () => {
              await addStat($, 'pats')
              await setMood($, 'happy', 'pat')
            }}
          />
        </Box>
        <Text dimColor>Size on the desktop:</Text>
        <Box>
          {SIZES.map(option => (
            <Button
              key={`size-${option.key}`}
              label={Math.abs(option.size - current) < 0.01 ? `• ${option.label}` : option.label}
              onPress={() => setSize($, option.size)}
            />
          ))}
        </Box>
      </Box>
    )
  })
}
