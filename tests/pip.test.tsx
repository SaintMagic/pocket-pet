import { expect, test } from 'claude-code/testing'

const PANE = {
  plugin: 'pocket-pet',
  component: 'Pane',
  requestId: 'pocket-pet',
  props: {
    title: 'Pip',
    isFocused: false,
    bodyColumns: 40,
    placement: 'dock',
    scroll: { offset: 0, bodyRows: 20 },
    view: {},
  },
} as const

const SURFACES = ['terminal', 'desktop'] as const

// Stand-ins for the parts of the app the tests do not exercise.
const written: Record<string, string> = {}
const launched: string[][] = []

function engine(on: any) {
  const env: Record<string, string> = { USERPROFILE: 'C:/Users/test', CLAUDE_CODE_HOST_SESSION_ID: 'local_abc' }
  on('env.get', (_: unknown, e: any) => ({ value: env[e.name] }))
  on('session.id', () => ({ value: 'chat-1' }))
  on('session.cwd', () => ({ value: 'C:\\work\\pip' }))
  on('fs.remove', (_: unknown, e: any) => {
    delete written[e.path]
    return { value: undefined }
  })
  on('fs.write', (_: unknown, e: any) => {
    written[e.path] = e.content ?? e.text ?? e.data
    return { value: {} }
  })
  on('fs.read', (_: unknown, e: any) => ({ value: written[e.path] ?? '{"size":1}' }))
  on('process.run', (_: unknown, e: any) => {
    launched.push([...e.argv])
    return { value: { exitCode: 0, stdout: '', stderr: '' } }
  })
  const store = new Map<string, unknown>()
  let now = 1_000
  on('clock.now', () => ({ value: (now += 10) }))
  on('clock.every', () => ({ value: {} }))
  on('store.get', (_: unknown, e: any) => ({ value: store.get(e.key) }))
  on('store.set', (_: unknown, e: any) => {
    store.set(e.key, e.value)
    return { value: undefined }
  })
}

test('session start registers /pip, starts the desktop Pip and the panel shows an idle Pip', async ($, on) => {
  engine(on)
  const opened: string[] = []
  const commands: string[] = []
  on('command.register', (_, e) => {
    commands.push(e.name)
    return { value: { command: e.name } }
  })
  on('ui.open', (_, e) => {
    opened.push(e.id)
    return { value: { isPlaced: true } }
  })
  on('session.start', (_, e) => ({ cwd: e.cwd }))

  await $.session.start({ cwd: '/', surface: 'desktop', isInteractive: true })
  expect(commands).toEqual(['pip', 'pip-panel'])
  expect(opened).toEqual([])
  expect(launched.some(a => a.join(' ').includes('pip.ps1'))).toBe(true)
  const paths = Object.keys(written).map(p => p.split('\\').join('/'))
  expect(paths).toEqual(['C:/Users/test/.claude/pocket-pet/chats/chat-1.json'])
  const state = JSON.parse(Object.values(written)[0] ?? '{}')
  expect(state.kind).toBe('idle')
  expect(state.line).toBe('Hanging out.')
  expect(state.hostId).toBe('local_abc')
  expect(state.folder).toBe('pip')
  expect(state.busySince).toBe(0)

  for (const surface of SURFACES) {
    const ui = await $.ui.mount({ ...PANE, surface })
    expect((await ui.find({ type: 'Text', text: /Hanging out/ }))?.text).toBe('Hanging out.')
    expect((await ui.find({ type: 'Text', text: /Tasks done/ }))?.text).toBe(
      'Tasks done: 0 · Snacks: 0 · Pats: 0',
    )
    await ui.unmount()
  }
})

test('a failing tool call makes Pip say which tool failed', async ($, on) => {
  engine(on)
  on('tool.call', () => ({ result: {}, isError: true, text: 'boom' }))

  await $.tool.call({ tool: 'Bash', command: 'false' })

  for (const surface of SURFACES) {
    const ui = await $.ui.mount({ ...PANE, surface })
    expect((await ui.find({ type: 'Text', text: /Ouch/ }))?.text).toBe('Ouch, Bash failed.')
    await ui.unmount()
  }
})

test('a tool call that works leaves Pip thinking, not hurt', async ($, on) => {
  engine(on)
  on('tool.call', () => ({ result: {} }))

  await $.tool.call({ tool: 'Bash', command: 'ls' })

  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect((await ui.find({ type: 'Text', text: /Thinking/ }))?.text).toBe('Thinking it over…')
  await ui.unmount()
})

test('Feed and Pat count up and cheer Pip', async ($, on) => {
  engine(on)
  for (const surface of SURFACES) {
    const ui = await $.ui.mount({ ...PANE, surface })
    await ui.press({ key: 'feed' })
    expect((await ui.find({ type: 'Text', text: /Yum/ }))?.text).toBe('Yum! Thank you.')
    await ui.press({ key: 'pat' })
    expect((await ui.find({ type: 'Text', text: /Purr/ }))?.text).toBe('Purr…')
    await ui.unmount()
  }

  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect((await ui.find({ type: 'Text', text: /Tasks done/ }))?.text).toBe(
    'Tasks done: 0 · Snacks: 2 · Pats: 2',
  )
  await ui.unmount()
})

test('the size buttons save the desktop size and mark the chosen one', async ($, on) => {
  engine(on)
  const ui = await $.ui.mount({ ...PANE, surface: 'desktop' })
  expect((await ui.find({ type: 'Button', key: 'size-medium' }))?.props?.label).toBe('• Medium')
  await ui.press({ key: 'size-large' })
  const saved = Object.entries(written).find(([path]) => path.split('\\').join('/').endsWith('/pocket-pet/settings.json'))
  expect(JSON.parse(saved?.[1] ?? '{}')).toEqual({ size: 1.35 })
  expect((await ui.find({ type: 'Button', key: 'size-large' }))?.props?.label).toBe('• Large')
  expect((await ui.find({ type: 'Button', key: 'size-medium' }))?.props?.label).toBe('Medium')
  await ui.unmount()
})

function chat() {
  const entry = Object.entries(written).find(([path]) => path.split('\\').join('/').endsWith('/chats/chat-1.json'))
  return JSON.parse(entry?.[1] ?? '{}')
}

test('a helper (subagent) is counted while it runs, and work starts the timer', async ($, on) => {
  engine(on)
  let during = -1
  let busyDuring = 0
  on('tool.call', () => {
    during = chat().helpers
    busyDuring = chat().busySince
    return { result: {} }
  })
  await $.tool.call({ tool: 'Agent', description: 'x', prompt: 'y' } as any)
  expect(during).toBe(1)
  expect(busyDuring).toBeGreaterThan(0)
  expect(chat().helpers).toBe(0)
})

test('compacting shows its own state and the chat file goes when the session ends', async ($, on) => {
  engine(on)
  let kindDuring = ''
  on('session.end', () => ({ sessionId: 'chat-1' }))
  on('session.compact', () => {
    kindDuring = chat().kind
    return { messages: [{ role: "user", text: "hi", toolUses: [] }] }
  })
  await $.session.compact({ trigger: 'manual', messages: [{ role: "user", text: "hi", toolUses: [] }] } as any)
  expect(kindDuring).toBe('compacting')
  expect(chat().kind).toBe('thinking')
  await $.session.end({ reason: 'exit' } as any)
  expect(Object.keys(written).some(p => p.endsWith('chat-1.json'))).toBe(false)
})
