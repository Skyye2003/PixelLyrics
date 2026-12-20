import type { AppSettings, AppState, HistoryEntry, MusicPlayer, SongTheme, SourceCandidate } from './types';

interface WebView2Host {
  postMessage: (msg: unknown) => void;
  addEventListener: (event: string, listener: (ev: { data: unknown }) => void) => void;
  removeEventListener: (event: string, listener: (ev: { data: unknown }) => void) => void;
}

declare global {
  interface Window {
    chrome?: {
      webview?: WebView2Host;
    };
  }
}

type StateListener = (state: AppState) => void;
type EventListener = (name: string, data: unknown) => void;

const MOCK_PRESETS: SongTheme[] = [
  { id: 'sweet-pop', label: '甜美轻快', reason: '按歌名意象「cake」生成', screenColorHex: '#FF6B9D', lightColorHex: '#FF6B9D', lightMode: 4, lightSpeed: 10, custom: false },
  { id: 'ocean-breeze', label: '晴空海风', reason: '已切换并记住这首歌的专属灵感', screenColorHex: '#38BDF8', lightColorHex: '#38BDF8', lightMode: 2, lightSpeed: 7, custom: true },
  { id: 'cyber-neon', label: '都市霓虹', reason: '已切换并记住这首歌的专属灵感', screenColorHex: '#C084FC', lightColorHex: '#C084FC', lightMode: 5, lightSpeed: 12, custom: true },
  { id: 'sunset-warmth', label: '落日余晖', reason: '已切换并记住这首歌的专属灵感', screenColorHex: '#FF9F43', lightColorHex: '#FF9F43', lightMode: 1, lightSpeed: 7, custom: true },
  { id: 'rock-ignite', label: '炽热燃系', reason: '已切换并记住这首歌的专属灵感', screenColorHex: '#FF4D2E', lightColorHex: '#FF4D2E', lightMode: 6, lightSpeed: 14, custom: true },
];

const MOCK_LINES = [
  { timestampMs: 12000, text: '当我和世界不一样 那就让我不一样' },
  { timestampMs: 18500, text: '坚持对我来说 就是以刚克刚' },
  { timestampMs: 25200, text: '我如果对自己妥协 如果对自己说谎' },
  { timestampMs: 31800, text: '即使别人原谅 我也不能原谅' },
  { timestampMs: 38400, text: '最美的愿望 一定最疯狂' },
  { timestampMs: 44600, text: '我就是我自己的神 在我活的地方' },
  { timestampMs: 51500, text: '我和我最后的倔强 握紧双手绝对不放' },
];

export const INITIAL_STATE: AppState = {
  running: false,
  stopping: false,
  playback: 'Stopped',
  title: null,
  artist: null,
  album: null,
  song: null,
  positionMs: 0,
  durationMs: 0,
  check: '待机中',
  display: '等待启动',
  busy: false,
  settled: false,
  needsSource: false,
  trial: false,
  source: null,
  lyricsPlatform: null,
  fallbackUsed: false,
  sourceNotice: '',
  currentFrameText: null,
  screenTextEffect: 'static',
  screenMode: 'idle',
  activeClockStyle: 1,
  activeSongTheme: null,
  activeLineIndex: -1,
  liveLines: [],
  mapping: null,
  device: {
    connected: false,
    status: '正在检测 USB 歌词屏…',
    reasonCode: 'waiting',
    detail: '请通过 USB 数据线连接漫步者花再 Halo 像素屏音响，并确认音响处于 USB 声卡模式。',
    devicePath: null,
    endpointCount: 0,
    candidateCount: 0,
    successfulWrites: 0,
    consecutiveFailures: 0,
    lastError: null,
  },
  settings: {
    autoRun: false,
    authorized: false,
    displayContentMode: 'TitleOnly',
    autoSongTheme: true,
    scrollLongTitle: true,
    savedThemeCount: 0,
    mode: 'Auto',
    offsetMs: 0,
    displayWidthUnits: 32,
    pageHoldMs: 2800,
    paginationMode: 'Adaptive',
    crossPlatformFallback: true,
    clockStyle: 1,
    idleClockEnabled: true,
    idleClockDelayMs: 5000,
    trackIntroEnabled: false,
    trackIntroHoldMs: 3000,
    noLyricsTitleHoldMs: 5000,
    pollIntervalMs: 200,
    trackSettleMs: 600,
    requestTimeoutMs: 10000,
    themePreference: 'system',
    systemTheme: 'dark',
    screenColorHex: '#FF9F43',
    syncAtmosphereLight: false,
    lightMode: 3,
    lightColorHex: '#FF9F43',
    lightSpeed: 16,
    loginStartup: false,
  },
  diagnostics: {
    runId: '—',
    parameterVersion: 0,
    settingsPath: '%LOCALAPPDATA%\\PixelLyrics\\desktop-settings.json',
    logsPath: '%LOCALAPPDATA%\\PixelLyrics\\Logs',
    logs: [],
  },
};

function createPreviewMockState(): AppState {
  return {
    ...INITIAL_STATE,
    running: true,
    playback: 'Playing',
    title: 'Cake',
    artist: 'Melanie Martinez',
    album: 'Cry Baby (Deluxe)',
    song: {
      id: 'preview-song-cake',
      title: 'Cake',
      artist: 'Melanie Martinez',
      album: 'Cry Baby (Deluxe)',
      durationSec: 199,
    },
    positionMs: 48200,
    durationMs: 199000,
    check: '歌名模式 · 甜美轻快',
    display: '歌名显示中',
    settled: true,
    source: 'QQMusic',
    currentFrameText: 'Cake - Melanie Martinez',
    screenTextEffect: 'static',
    screenMode: 'title',
    activeClockStyle: 3,
    activeSongTheme: MOCK_PRESETS[0],
    activeLineIndex: 3,
    liveLines: MOCK_LINES,
    device: {
      connected: true,
      status: '歌词屏已连接',
      reasonCode: 'connected',
      detail: 'USB HID 屏幕端点就绪（VID_2D99 / PID_A106 / MI_04），通信正常。',
      devicePath: '\\\\?\\hid#vid_2d99&pid_a106&mi_04&col02',
      endpointCount: 1,
      candidateCount: 1,
      successfulWrites: 92,
      consecutiveFailures: 0,
      lastError: null,
    },
    settings: {
      ...INITIAL_STATE.settings,
      authorized: true,
      displayContentMode: 'TitleOnly',
      autoSongTheme: true,
      clockStyle: 3,
    },
    diagnostics: {
      ...INITIAL_STATE.diagnostics,
      runId: 'b7e21d40',
      parameterVersion: 1,
      logs: [
        '[23:44:02] USB HID 歌词屏连接就绪（VID_2D99 / PID_A106）。',
        '[23:44:03] 已为当前曲目套用视觉方案：甜美轻快（屏色 #FF6B9D / 灯效模式 4）。',
      ],
    },
  };
}

class PixelBridge {
  private readonly webview: WebView2Host | null;
  private readonly pending = new Map<string, { resolve: (v: any) => void; reject: (e: Error) => void }>();
  private readonly stateListeners = new Set<StateListener>();
  private readonly eventListeners = new Set<EventListener>();
  private state: AppState;
  private reqCounter = 0;
  private mockPresetIdx = 0;
  private mockHistory: HistoryEntry[] = [
    {
      key: 'QQMusic:preview-song-001',
      playback: 'QQMusic',
      song: { id: 'preview-song-001', title: '倔强 (Live)', artist: '五月天', album: '2024 上海演唱会', durationSec: 241 },
      mapping: { platform: 'NetEaseMusic', songId: '186016' },
      confirmed: true,
      updated: '2026-12-20 23:12',
    },
  ];

  constructor() {
    this.webview = window.chrome?.webview ?? null;
    this.state = this.webview ? INITIAL_STATE : createPreviewMockState();

    if (this.webview) {
      this.webview.addEventListener('message', (ev) => {
        const msg = typeof ev.data === 'string' ? JSON.parse(ev.data) : ev.data;
        if (!msg || typeof msg !== 'object') return;
        if (msg.type === 'state') {
          const prevLines = this.state.liveLines;
          this.state = {
            ...msg,
            liveLines: msg.linesUpdated ? (msg.liveLines ?? []) : prevLines,
          };
          this.emitState();
        } else if (msg.type === 'reply' && msg.id) {
          const entry = this.pending.get(msg.id);
          if (entry) {
            this.pending.delete(msg.id);
            if (msg.ok) entry.resolve(msg.data);
            else entry.reject(new Error(msg.error || '操作失败'));
          }
        } else if (msg.type === 'event' && msg.name) {
          this.eventListeners.forEach((fn) => fn(msg.name, msg.data));
        }
      });
      this.invoke('getState').catch(() => {});
    } else {
      window.setInterval(() => {
        if (!this.state.running || this.state.playback !== 'Playing') return;
        const nextPos = (this.state.positionMs + 250) % Math.max(1000, this.state.durationMs);
        let idx = -1;
        for (let i = 0; i < this.state.liveLines.length; i++) {
          if (this.state.liveLines[i].timestampMs <= nextPos - this.state.settings.offsetMs) idx = i;
        }
        this.state = {
          ...this.state,
          positionMs: nextPos,
          activeLineIndex: idx,
        };
        this.emitState();
      }, 250);
    }
  }

  get isNativeHost(): boolean {
    return this.webview !== null;
  }

  get currentState(): AppState {
    return this.state;
  }

  subscribe(fn: StateListener): () => void {
    this.stateListeners.add(fn);
    fn(this.state);
    return () => this.stateListeners.delete(fn);
  }

  onEvent(fn: EventListener): () => void {
    this.eventListeners.add(fn);
    return () => this.eventListeners.delete(fn);
  }

  private emitState() {
    this.stateListeners.forEach((fn) => fn(this.state));
  }

  invoke<T = unknown>(action: string, payload?: unknown): Promise<T> {
    if (!this.webview) return this.handleMock(action, payload) as Promise<T>;
    const id = `req_${++this.reqCounter}`;
    return new Promise<T>((resolve, reject) => {
      this.pending.set(id, { resolve, reject });
      this.webview!.postMessage({ id, action, payload });
    });
  }

  private async handleMock(action: string, payload: any): Promise<any> {
    switch (action) {
      case 'start':
        this.state = {
          ...this.state,
          running: true,
          playback: 'Playing',
          screenMode: this.state.settings.displayContentMode === 'TitleOnly' ? 'title' : 'lyrics',
          display: this.state.settings.displayContentMode === 'TitleOnly' ? '歌名显示中' : '歌词同步中',
          settings: { ...this.state.settings, authorized: true },
        };
        this.emitState();
        return { started: true };
      case 'stop':
        this.state = {
          ...this.state,
          running: false,
          playback: 'Stopped',
          screenMode: 'clock',
          display: `时钟样式 ${this.state.settings.clockStyle}`,
        };
        this.emitState();
        return { stopped: true };
      case 'updateSettings': {
        const nextSettings = { ...this.state.settings, ...(payload as Partial<AppSettings>) };
        const isTitle = nextSettings.displayContentMode === 'TitleOnly';
        this.state = {
          ...this.state,
          settings: nextSettings,
          screenMode: this.state.running ? (isTitle ? 'title' : 'lyrics') : this.state.screenMode,
          currentFrameText: isTitle
            ? [this.state.title, this.state.artist].filter(Boolean).join(' - ')
            : (this.state.liveLines[this.state.activeLineIndex]?.text ?? this.state.currentFrameText),
        };
        this.emitState();
        return this.state.settings;
      }
      case 'rerollSongTheme': {
        this.mockPresetIdx = (this.mockPresetIdx + 1) % MOCK_PRESETS.length;
        const theme = { ...MOCK_PRESETS[this.mockPresetIdx], custom: true };
        this.state = { ...this.state, activeSongTheme: theme, check: `歌名模式 · ${theme.label}` };
        this.emitState();
        return { theme };
      }
      case 'saveSongTheme': {
        const theme: SongTheme = {
          id: payload.themeId || 'custom',
          label: payload.label || '专属方案',
          reason: '已为这首歌固定专属配色与动效',
          screenColorHex: payload.screenColorHex,
          lightColorHex: payload.lightColorHex || payload.screenColorHex,
          lightMode: payload.lightMode,
          lightSpeed: payload.lightSpeed ?? 8,
          custom: true,
        };
        this.state = { ...this.state, activeSongTheme: theme, check: `歌名模式 · ${theme.label}` };
        this.emitState();
        return { saved: true };
      }
      case 'resetSongTheme': {
        this.mockPresetIdx = 0;
        const theme = MOCK_PRESETS[0];
        this.state = { ...this.state, activeSongTheme: theme, check: `歌名模式 · ${theme.label}` };
        this.emitState();
        return { reset: true };
      }
      case 'hardware':
        if (payload.kind === 'showClock') {
          this.state = {
            ...this.state,
            screenMode: 'clock',
            activeClockStyle: payload.style ?? this.state.settings.clockStyle,
            settings: { ...this.state.settings, clockStyle: payload.style ?? this.state.settings.clockStyle },
          };
        } else if (payload.kind === 'setScreenColor') {
          this.state = {
            ...this.state,
            settings: {
              ...this.state.settings,
              screenColorHex: payload.colorHex ?? this.state.settings.screenColorHex,
              syncAtmosphereLight: Boolean(payload.syncAtmosphere),
            },
          };
        } else if (payload.kind === 'setLight') {
          this.state = {
            ...this.state,
            settings: {
              ...this.state.settings,
              lightMode: payload.lightMode ?? this.state.settings.lightMode,
              lightColorHex: payload.colorHex ?? this.state.settings.lightColorHex,
              lightSpeed: payload.lightSpeed ?? this.state.settings.lightSpeed,
            },
          };
        } else if (payload.kind === 'testScreen') {
          this.state = { ...this.state, screenMode: 'title', currentFrameText: 'PixelLyrics 测试' };
        } else if (payload.kind === 'clearScreen') {
          this.state = { ...this.state, screenMode: 'idle', currentFrameText: '' };
        } else if (payload.kind === 'showSpectrum') {
          this.state = { ...this.state, screenMode: 'spectrum' };
        }
        this.emitState();
        return { ok: true, device: this.state.device };
      case 'searchSources': {
        const platform: MusicPlayer = payload.platform;
        const candidates: SourceCandidate[] = [
          {
            songId: '186016',
            title: 'Cake',
            singers: 'Melanie Martinez',
            album: 'Cry Baby (Deluxe)',
            durationSec: 199,
            accepted: true,
            reason: '试用后确认时间轴',
            platform,
          },
        ];
        return { candidates };
      }
      case 'getHistory':
        return { entries: this.mockHistory };
      case 'hideHistory':
        this.mockHistory = this.mockHistory.filter((e) => !payload.keys.includes(e.key));
        return { entries: this.mockHistory };
      case 'removeHistory':
        this.mockHistory = this.mockHistory.filter((e) => e.song.id !== payload.song.id);
        return { entries: this.mockHistory };
      case 'clearLogs':
        this.state = { ...this.state, diagnostics: { ...this.state.diagnostics, logs: [] } };
        this.emitState();
        return { cleared: true };
      default:
        return { ok: true };
    }
  }
}

export const bridge = new PixelBridge();
