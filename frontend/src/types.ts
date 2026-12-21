export type PlayerMode = 'Auto' | 'QQMusic' | 'NetEaseMusic';
export type MusicPlayer = 'QQMusic' | 'NetEaseMusic';
export type DisplayContentMode = 'TitleOnly' | 'Lyrics';
export type PaginationMode = 'Adaptive' | 'Fixed' | 'NativeScroll';
export type ThemePreference = 'system' | 'light' | 'dark';
export type NavTab = 'console' | 'sources' | 'hardware' | 'settings';

export interface LiveLyricLine {
  timestampMs: number;
  text: string;
}

export interface SongTheme {
  id: string;
  label: string;
  reason: string;
  screenColorHex: string;
  lightColorHex: string;
  lightMode: number;
  lightSpeed: number;
  custom: boolean;
}

export interface SongInfo {
  id: string;
  title: string;
  artist: string;
  album: string;
  durationSec: number;
}

export interface DeviceDiagnostics {
  connected: boolean;
  status: string;
  reasonCode: string;
  detail: string;
  devicePath?: string | null;
  endpointCount: number;
  candidateCount: number;
  successfulWrites: number;
  consecutiveFailures: number;
  lastError?: string | null;
}

export interface AppSettings {
  autoRun: boolean;
  authorized: boolean;
  displayContentMode: DisplayContentMode;
  autoSongTheme: boolean;
  scrollLongTitle: boolean;
  savedThemeCount: number;
  mode: PlayerMode;
  offsetMs: number;
  displayWidthUnits: number;
  pageHoldMs: number;
  paginationMode: PaginationMode;
  crossPlatformFallback: boolean;
  clockStyle: number;
  idleClockEnabled: boolean;
  idleClockDelayMs: number;
  trackIntroEnabled: boolean;
  trackIntroHoldMs: number;
  noLyricsTitleHoldMs: number;
  pollIntervalMs: number;
  trackSettleMs: number;
  requestTimeoutMs: number;
  themePreference: ThemePreference;
  systemTheme: 'light' | 'dark';
  screenColorHex: string;
  syncAtmosphereLight: boolean;
  lightMode: number;
  lightColorHex: string;
  lightSpeed: number;
  loginStartup: boolean;
}

export interface DiagnosticsInfo {
  runId: string;
  parameterVersion: number;
  settingsPath: string;
  logsPath: string;
  logs: string[];
}

export interface AppState {
  running: boolean;
  stopping: boolean;
  playback: string;
  title?: string | null;
  artist?: string | null;
  album?: string | null;
  song?: SongInfo | null;
  positionMs: number;
  durationMs: number;
  check: string;
  display: string;
  busy: boolean;
  settled: boolean;
  needsSource: boolean;
  trial: boolean;
  source?: MusicPlayer | null;
  lyricsPlatform?: MusicPlayer | null;
  lyricsProvider?: string | null;
  fallbackUsed: boolean;
  sourceNotice: string;
  currentFrameText?: string | null;
  screenTextEffect: 'static' | 'scroll';
  screenMode: 'idle' | 'title' | 'lyrics' | 'clock' | 'spectrum';
  activeClockStyle: number;
  activeSongTheme?: SongTheme | null;
  activeLineIndex: number;
  liveLines: LiveLyricLine[];
  mapping?: { platform: MusicPlayer; songId: string } | null;
  device: DeviceDiagnostics;
  settings: AppSettings;
  diagnostics: DiagnosticsInfo;
}

export interface SourceCandidate {
  songId: string;
  title: string;
  singers: string;
  album: string;
  durationSec: number;
  accepted: boolean;
  reason: string;
  platform: MusicPlayer;
}

export interface HistoryEntry {
  key: string;
  playback: MusicPlayer;
  song: SongInfo;
  mapping?: { platform: MusicPlayer; songId: string } | null;
  confirmed: boolean;
  updated: string;
}
