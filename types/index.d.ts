export type Mood =
  | 'idle'
  | 'thinking'
  | 'working'
  | 'compacting'
  | 'waiting'
  | 'question'
  | 'happy'
  | 'oops'
  | 'sleepy'
export type PetMood = { kind: Mood; detail: string; since: number }
export type PetStats = { tasksDone: number; snacks: number; pats: number }

declare module 'claude-code' {
  interface PluginState {
    'pocket-pet': {
      mood: PetMood
      frame: number
      stats: PetStats
      size: number
      /** When the current stretch of work began (epoch ms), 0 when not busy. */
      busySince: number
      /** Helpers (subagents) this chat is running now. */
      helpers: number
      /** When this chat last wrote its file (epoch ms): the overlay's heartbeat. */
      beat: number
    }
  }
}
