import { useEffect, useRef, useState } from 'react';
import {
  AlertCircle,
  Check,
  Clock,
  Disc3,
  Lightbulb,
  Minus,
  Palette,
  Play,
  Plus,
  RefreshCw,
  RotateCcw,
  Search,
  ShieldCheck,
  Shuffle,
  Sparkles,
  Square,
  WifiOff,
} from 'lucide-react';
import type { AppSettings, AppState, PlayerMode } from '../types';
import { PixelMatrixDisplay } from './PixelMatrixDisplay';

interface Props {
  state: AppState;
  onStart: (authorize?: boolean) => void;
  onStop: () => void;
  onModeChange: (mode: PlayerMode) => void;
  onPatchSettings: (patch: Partial<AppSettings>, msg?: string) => Promise<void>;
  onOffsetDelta: (delta: number) => void;
  onOffsetReset: () => void;
  onRecheck: () => void;
  onOpenSourceDrawer: () => void;
  onGoHardware: () => void;
  onRerollTheme: () => Promise<void>;
  onSaveSongTheme: (payload: {
    screenColorHex: string;
    lightColorHex: string;
    lightMode: number;
    lightSpeed: number;
    label?: string;
  }) => Promise<void>;
  onResetSongTheme: () => Promise<void>;
}

const LIGHT_MODES = [
  { id: 1, name: '呼吸' },
  { id: 2, name: '流彩' },
  { id: 3, name: '纯色' },
  { id: 4, name: '涟漪' },
  { id: 5, name: '流光' },
  { id: 6, name: '幻影' },
];

const QUICK_COLORS = [
  '#FF6B9D',
  '#38BDF8',
  '#818CF8',
  '#FF4D2E',
  '#C084FC',
  '#FF9F43',
  '#34D399',
  '#FACC15',
  '#F4F4F5',
];

function formatTime(ms: number): string {
  const totalSec = Math.max(0, Math.floor(ms / 1000));
  const m = Math.floor(totalSec / 60);
  const s = totalSec % 60;
  return `${m}:${String(s).padStart(2, '0')}`;
}

function playerLabel(source?: string | null): string {
  if (source === 'QQMusic') return 'QQ 音乐';
  if (source === 'NetEaseMusic') return '网易云音乐';
  return '自动识别';
}

export function ConsoleView({
  state,
  onStart,
  onStop,
  onModeChange,
  onPatchSettings,
  onOffsetDelta,
  onOffsetReset,
  onRecheck,
  onOpenSourceDrawer,
  onGoHardware,
  onRerollTheme,
  onSaveSongTheme,
  onResetSongTheme,
}: Props) {
  const activeLineRef = useRef<HTMLDivElement | null>(null);
  const [editingTheme, setEditingTheme] = useState(false);
  const [draftColor, setDraftColor] = useState('#FF9F43');
  const [draftLightMode, setDraftLightMode] = useState(4);
  const [draftLightSpeed, setDraftLightSpeed] = useState(8);

  useEffect(() => {
    activeLineRef.current?.scrollIntoView({
      behavior: 'smooth',
      block: 'center',
    });
  }, [state.activeLineIndex, state.song?.id]);

  useEffect(() => {
    if (state.activeSongTheme) {
      setDraftColor(state.activeSongTheme.screenColorHex);
      setDraftLightMode(state.activeSongTheme.lightMode);
      setDraftLightSpeed(state.activeSongTheme.lightSpeed);
    }
  }, [state.activeSongTheme?.id, state.activeSongTheme?.screenColorHex, state.activeSongTheme?.lightMode]);

  const progressPct =
    state.durationMs > 0 ? Math.min(100, Math.max(0, (state.positionMs / state.durationMs) * 100)) : 0;

  const hasTrack = Boolean(state.title);
  const hasLyrics = state.liveLines.length > 0;
  const needsAuth = !state.settings.authorized;

  const useSongTheme = state.settings.autoSongTheme && state.activeSongTheme != null;
  const ledColor = useSongTheme ? state.activeSongTheme!.screenColorHex : state.settings.screenColorHex;
  const ambientColor = useSongTheme ? state.activeSongTheme!.lightColorHex : state.settings.lightColorHex;
  const ambientMode = useSongTheme ? state.activeSongTheme!.lightMode : state.settings.lightMode;
  const activeLightName = LIGHT_MODES.find((m) => m.id === ambientMode)?.name ?? '纯色';

  const trackDisplayTitle = hasTrack
    ? [state.title, state.artist].filter(Boolean).join(' - ')
    : null;
  const previewMode =
    hasTrack && state.running && state.screenMode !== 'clock' && state.screenMode !== 'spectrum'
      ? 'title'
      : state.screenMode;
  const previewFrameText =
    previewMode === 'title' ? trackDisplayTitle : state.currentFrameText;
  const previewTextEffect =
    previewMode === 'title' && trackDisplayTitle && trackDisplayTitle.length > 22
      ? 'scroll'
      : 'static';

  return (
    <div className="flex h-full flex-col gap-3.5">
      {/* Top 1:1 Hardware Pixel Matrix Preview (Shows crisp Title - Artist + Song Color & Ambient Strip; Physical speaker plays real-time lyrics) */}
      <PixelMatrixDisplay
        screenMode={previewMode}
        frameText={previewFrameText}
        textEffect={previewTextEffect}
        clockStyle={state.activeClockStyle}
        ledColor={ledColor}
        ambientColor={ambientColor}
        ambientMode={ambientMode}
        device={state.device}
        running={state.running}
        playback={state.playback}
      />

      {/* Device Disconnect / Actionable Banner */}
      {!state.device.connected && (
        <div
          className="flex items-center justify-between gap-3 rounded-xl px-4 py-2 text-xs"
          style={{
            backgroundColor: 'var(--bg-surface)',
            border: '1px solid var(--border-hairline)',
          }}
        >
          <div className="flex items-center gap-2.5 min-w-0">
            <WifiOff className="h-4 w-4 shrink-0" style={{ color: 'var(--warn)' }} />
            <div className="truncate">
              <span className="font-medium">{state.device.status}</span>
              <span className="mx-2 opacity-40">·</span>
              <span style={{ color: 'var(--ink-secondary)' }}>{state.device.detail}</span>
            </div>
          </div>
          <button
            onClick={onGoHardware}
            className="shrink-0 rounded-lg px-2.5 py-1 font-medium cursor-pointer"
            style={{ backgroundColor: 'var(--bg-subtle)', color: 'var(--ink-primary)' }}
          >
            排查连接
          </button>
        </div>
      )}

      {/* Main Stage: Compact Song Visual Theme Strip + Full Apple Music Live Synced Lyrics */}
      <div
        className="relative flex min-h-0 flex-1 flex-col rounded-2xl p-5"
        style={{
          backgroundColor: 'var(--bg-surface)',
          border: '1px solid var(--border-hairline)',
        }}
      >
        {/* Track Header */}
        <div
          className="flex items-start justify-between gap-4 pb-3"
          style={{ borderBottom: '1px solid var(--border-hairline)' }}
        >
          <div className="min-w-0 flex-1">
            <div className="flex flex-wrap items-center gap-2">
              <h1 className="truncate text-xl font-semibold tracking-tight">
                {hasTrack ? state.title : state.running ? '等待播放器开始播放' : 'PixelLyrics 已就绪'}
              </h1>
              {state.running && state.source && (
                <span
                  className="shrink-0 rounded-full px-2.5 py-0.5 text-[11px] font-medium"
                  style={{ backgroundColor: 'var(--bg-subtle)', color: 'var(--ink-secondary)' }}
                >
                  {playerLabel(state.source)}
                </span>
              )}
              {state.fallbackUsed && (state.lyricsProvider || state.lyricsPlatform) && (
                <span
                  className="shrink-0 rounded-full px-2.5 py-0.5 text-[11px] font-medium"
                  style={{ backgroundColor: 'var(--accent-soft)', color: 'var(--accent)' }}
                >
                  {state.lyricsProvider ?? playerLabel(state.lyricsPlatform)} · 兜底
                </span>
              )}
              {state.trial && (
                <span
                  className="shrink-0 rounded-full px-2.5 py-0.5 text-[11px] font-medium"
                  style={{ backgroundColor: 'var(--accent-soft)', color: 'var(--accent)' }}
                >
                  试用中
                </span>
              )}
            </div>
            <p className="mt-0.5 truncate text-xs" style={{ color: 'var(--ink-secondary)' }}>
              {hasTrack
                ? [state.artist, state.album].filter(Boolean).join(' · ') || state.check
                : state.running
                  ? state.sourceNotice || '打开 QQ 音乐或网易云音乐播放任意歌曲即可自动同步'
                  : '点阵屏显示「歌名 - 歌手」并自动配色，下方同步展示实时歌词'}
            </p>
          </div>

          {/* Right Track Actions */}
          <div className="flex shrink-0 items-center gap-2">
            {hasTrack && state.running && (
              <>
                <button
                  onClick={onRecheck}
                  disabled={state.busy}
                  title="重新核对当前曲目歌词"
                  className="flex items-center gap-1.5 rounded-lg px-2.5 py-1.5 text-xs font-medium cursor-pointer disabled:opacity-40"
                  style={{ backgroundColor: 'var(--bg-subtle)', color: 'var(--ink-primary)' }}
                >
                  <RefreshCw className={`h-3.5 w-3.5 ${state.busy ? 'animate-spin' : ''}`} />
                  <span>核对</span>
                </button>
                <button
                  onClick={onOpenSourceDrawer}
                  className="flex items-center gap-1.5 rounded-lg px-3 py-1.5 text-xs font-medium cursor-pointer"
                  style={{
                    backgroundColor: state.needsSource || state.trial ? 'var(--accent)' : 'var(--bg-subtle)',
                    color: state.needsSource || state.trial ? 'var(--accent-ink)' : 'var(--ink-primary)',
                  }}
                >
                  <Search className="h-3.5 w-3.5" />
                  <span>{state.trial ? '确认试用来源' : state.needsSource ? '选择歌词来源' : '更换来源'}</span>
                </button>
              </>
            )}
          </div>
        </div>

        {/* Compact Song Visual Theme Strip (Screen Color + RGB Light Effect per Song) */}
        {hasTrack && state.running && (
          <div className="py-2.5" style={{ borderBottom: '1px solid var(--border-hairline)' }}>
            <div className="flex flex-wrap items-center justify-between gap-2 text-xs">
              <div className="flex flex-wrap items-center gap-2 min-w-0">
                <span
                  className="flex items-center gap-1.5 rounded-full px-2.5 py-0.5 font-medium"
                  style={{
                    backgroundColor: `${ledColor}22`,
                    color: ledColor,
                  }}
                >
                  <Sparkles className="h-3 w-3" />
                  <span>
                    {state.settings.autoSongTheme
                      ? state.activeSongTheme?.label ?? '自动氛围'
                      : '固定配色'}
                  </span>
                </span>
                <span className="flex items-center gap-1 font-mono-num text-[11px]" style={{ color: 'var(--ink-secondary)' }}>
                  <span className="h-2.5 w-2.5 rounded-full" style={{ backgroundColor: ledColor }} />
                  <span>{ledColor}</span>
                </span>
                <span className="opacity-35">·</span>
                <span className="flex items-center gap-1 text-[11px]" style={{ color: 'var(--ink-secondary)' }}>
                  <Lightbulb className="h-3 w-3" style={{ color: ambientColor }} />
                  <span>{activeLightName}</span>
                </span>
                {state.settings.autoSongTheme && state.activeSongTheme?.reason && (
                  <span className="hidden truncate text-[11px] sm:inline" style={{ color: 'var(--ink-muted)' }}>
                    ({state.activeSongTheme.reason})
                  </span>
                )}
              </div>

              <div className="flex shrink-0 items-center gap-1.5">
                {state.settings.autoSongTheme && (
                  <>
                    <button
                      onClick={() => void onRerollTheme()}
                      title="换一套灵感并记住这首歌"
                      className="flex items-center gap-1 rounded-lg px-2 py-1 text-[11px] font-medium cursor-pointer"
                      style={{ backgroundColor: 'var(--bg-subtle)', color: 'var(--ink-primary)' }}
                    >
                      <Shuffle className="h-3 w-3" style={{ color: 'var(--accent)' }} />
                      <span>换灵感</span>
                    </button>
                    <button
                      onClick={() => setEditingTheme((v) => !v)}
                      title="自定义这首歌的颜色和动效"
                      className="flex items-center gap-1 rounded-lg px-2 py-1 text-[11px] font-medium cursor-pointer"
                      style={{
                        backgroundColor: editingTheme ? 'var(--accent)' : 'var(--bg-subtle)',
                        color: editingTheme ? 'var(--accent-ink)' : 'var(--ink-primary)',
                      }}
                    >
                      <Palette className="h-3 w-3" />
                      <span>{editingTheme ? '收起' : '微调'}</span>
                    </button>
                    {state.activeSongTheme?.custom && (
                      <button
                        onClick={() => void onResetSongTheme()}
                        title="恢复自动匹配方案"
                        className="rounded-lg p-1 cursor-pointer"
                        style={{ color: 'var(--ink-secondary)' }}
                      >
                        <RotateCcw className="h-3 w-3" />
                      </button>
                    )}
                  </>
                )}
                <button
                  onClick={() =>
                    void onPatchSettings(
                      { autoSongTheme: !state.settings.autoSongTheme },
                      state.settings.autoSongTheme ? '已关闭随歌自动配色' : '已开启随歌自动配色',
                    )
                  }
                  className="rounded-lg px-2 py-1 text-[11px] font-medium cursor-pointer"
                  style={{
                    backgroundColor: state.settings.autoSongTheme ? 'var(--accent-soft)' : 'var(--bg-subtle)',
                    color: state.settings.autoSongTheme ? 'var(--accent)' : 'var(--ink-muted)',
                  }}
                >
                  {state.settings.autoSongTheme ? '随歌配色 开' : '随歌配色 关'}
                </button>
              </div>
            </div>

            {/* Collapsible inline customizer */}
            {editingTheme && state.settings.autoSongTheme && (
              <div
                className="mt-2.5 flex flex-wrap items-center justify-between gap-2 rounded-xl px-3 py-2"
                style={{ backgroundColor: 'var(--bg-chassis)', border: '1px solid var(--border-strong)' }}
              >
                <div className="flex flex-wrap items-center gap-1.5">
                  {QUICK_COLORS.map((hex) => (
                    <button
                      key={hex}
                      aria-label={`选择颜色 ${hex}`}
                      onClick={() => setDraftColor(hex)}
                      className="h-5 w-5 rounded-full cursor-pointer"
                      style={{
                        backgroundColor: hex,
                        boxShadow:
                          draftColor.toUpperCase() === hex
                            ? `0 0 0 2px var(--bg-chassis), 0 0 0 3.5px var(--accent)`
                            : 'inset 0 0 0 1px rgba(0,0,0,0.2)',
                      }}
                    />
                  ))}
                  <input
                    type="color"
                    value={draftColor}
                    onChange={(e) => setDraftColor(e.target.value.toUpperCase())}
                    aria-label="自定义屏幕颜色"
                    className="h-5 w-5 cursor-pointer rounded border-0 bg-transparent p-0"
                  />
                </div>
                <div className="flex flex-wrap items-center gap-1">
                  {LIGHT_MODES.map((m) => (
                    <button
                      key={m.id}
                      onClick={() => setDraftLightMode(m.id)}
                      className="rounded-md px-2 py-0.5 text-[11px] font-medium cursor-pointer"
                      style={{
                        backgroundColor: draftLightMode === m.id ? 'var(--accent-soft)' : 'var(--bg-surface)',
                        color: draftLightMode === m.id ? 'var(--accent)' : 'var(--ink-secondary)',
                      }}
                    >
                      {m.name}
                    </button>
                  ))}
                  <button
                    onClick={async () => {
                      await onSaveSongTheme({
                        screenColorHex: draftColor,
                        lightColorHex: draftColor,
                        lightMode: draftLightMode,
                        lightSpeed: draftLightSpeed,
                        label: '自定义专属',
                      });
                      setEditingTheme(false);
                    }}
                    className="ml-1 flex items-center gap-1 rounded-md px-2.5 py-0.5 text-[11px] font-semibold cursor-pointer"
                    style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-ink)' }}
                  >
                    <Check className="h-3 w-3" />
                    <span>记住此歌</span>
                  </button>
                </div>
              </div>
            )}
          </div>
        )}

        {/* Full Apple Music Inspired Live Synced Lyrics Area */}
        <div className="relative min-h-0 flex-1 overflow-hidden">
          {!state.running && needsAuth ? (
            <div className="flex h-full flex-col items-center justify-center gap-3 px-6 text-center">
              <div
                className="flex h-11 w-11 items-center justify-center rounded-2xl"
                style={{ backgroundColor: 'var(--accent-soft)', color: 'var(--accent)' }}
              >
                <ShieldCheck className="h-5 w-5" />
              </div>
              <div className="max-w-md">
                <h2 className="text-sm font-semibold">首次使用授权</h2>
                <p className="mt-1 text-xs leading-relaxed" style={{ color: 'var(--ink-secondary)' }}>
                  允许 PixelLyrics 读取本机 QQ 音乐 / 网易云音乐播放曲目，向 USB 像素屏输出歌名、专属颜色与灯效，并匿名联网在下方展示实时歌词（歌词仅存内存，不落盘不入日志）。授权记住后无需重复勾选，随时可在设置中撤销。
                </p>
              </div>
              <button
                onClick={() => onStart(true)}
                className="mt-1 flex items-center gap-2 rounded-xl px-5 py-2.5 text-xs font-semibold transition-transform active:scale-[0.98] cursor-pointer"
                style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-ink)' }}
              >
                <Play className="h-3.5 w-3.5 fill-current" />
                <span>同意并开始同步</span>
              </button>
            </div>
          ) : hasLyrics ? (
            <div className="lyrics-fade-mask h-full overflow-y-auto px-1 py-10">
              <div className="flex max-w-2xl flex-col gap-3.5">
                {state.liveLines.map((line, idx) => {
                  const isActive = idx === state.activeLineIndex;
                  const distance = Math.abs(idx - state.activeLineIndex);
                  const opacity = isActive ? 1 : distance === 1 ? 0.58 : distance === 2 ? 0.36 : 0.22;
                  if (!line.text.trim()) return null;
                  return (
                    <div
                      key={`${line.timestampMs}-${idx}`}
                      ref={isActive ? activeLineRef : null}
                      className="transition-all duration-300"
                      style={{
                        opacity,
                        transform: isActive ? 'translateX(4px)' : 'translateX(0)',
                      }}
                    >
                      <p
                        className={
                          isActive
                            ? 'text-[21px] font-semibold leading-snug tracking-tight'
                            : 'text-[15px] font-normal leading-relaxed'
                        }
                        style={{ color: isActive ? 'var(--ink-primary)' : 'var(--ink-secondary)' }}
                      >
                        {line.text}
                      </p>
                    </div>
                  );
                })}
              </div>
            </div>
          ) : (
            <div className="flex h-full flex-col items-center justify-center gap-2.5 text-center">
              {state.needsSource ? (
                <>
                  <AlertCircle className="h-7 w-7" style={{ color: 'var(--accent)' }} />
                  <p className="text-sm font-medium">{state.check}</p>
                  <p className="text-xs" style={{ color: 'var(--ink-secondary)' }}>
                    音响已正常显示歌名与氛围灯效；如需在下方查看实时歌词，可手动选择歌词来源
                  </p>
                  <button
                    onClick={onOpenSourceDrawer}
                    className="mt-1 rounded-xl px-4 py-2 text-xs font-medium cursor-pointer"
                    style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-ink)' }}
                  >
                    选择歌词来源
                  </button>
                </>
              ) : (
                <>
                  <Disc3
                    className={`h-7 w-7 ${state.running && state.playback === 'Playing' ? 'animate-spin' : ''}`}
                    style={{ color: 'var(--ink-muted)', animationDuration: '6s' }}
                  />
                  <p className="text-sm font-medium" style={{ color: 'var(--ink-secondary)' }}>
                    {state.running ? state.check : '点击左下角「开始同步」点亮像素屏并显示实时歌词'}
                  </p>
                  <p className="text-xs" style={{ color: 'var(--ink-muted)' }}>
                    {state.running ? state.display : '顶部点阵屏固定显示「歌名 - 歌手」与专属配色，下方同步滚动歌词'}
                  </p>
                </>
              )}
            </div>
          )}
        </div>

        {/* Live Timeline Progress Bar */}
        <div className="pt-3" style={{ borderTop: '1px solid var(--border-hairline)' }}>
          <div className="h-1 w-full overflow-hidden rounded-full" style={{ backgroundColor: 'var(--bg-subtle)' }}>
            <div
              className="h-full rounded-full transition-[width] duration-200"
              style={{ width: `${progressPct}%`, backgroundColor: ledColor }}
            />
          </div>
          <div
            className="mt-1.5 flex items-center justify-between font-mono-num text-[11px]"
            style={{ color: 'var(--ink-muted)' }}
          >
            <span>{formatTime(state.positionMs)}</span>
            <span className="font-sans">{state.running ? state.check : '未启用同步'}</span>
            <span>{formatTime(state.durationMs)}</span>
          </div>
        </div>
      </div>

      {/* Bottom Tactile Control Dock */}
      <div
        className="flex flex-wrap items-center justify-between gap-3 rounded-2xl px-4 py-3"
        style={{
          backgroundColor: 'var(--bg-surface)',
          border: '1px solid var(--border-hairline)',
        }}
      >
        {/* Primary Run / Stop-to-Clock Button */}
        <div className="flex items-center gap-2">
          {!state.running ? (
            <button
              onClick={() => onStart(true)}
              className="flex items-center gap-2 rounded-xl px-4 py-2 text-xs font-semibold transition-transform active:scale-[0.98] cursor-pointer"
              style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-ink)' }}
            >
              <Play className="h-3.5 w-3.5 fill-current" />
              <span>开始同步</span>
            </button>
          ) : (
            <button
              onClick={onStop}
              disabled={state.stopping}
              className="flex items-center gap-2 rounded-xl px-4 py-2 text-xs font-semibold cursor-pointer disabled:opacity-50"
              style={{ backgroundColor: 'var(--bg-subtle)', color: 'var(--ink-primary)' }}
            >
              <Square className="h-3.5 w-3.5" />
              <span>{state.stopping ? '正在回钟…' : '停止并回钟'}</span>
            </button>
          )}
        </div>

        {/* Player Segmented Selector */}
        <div className="flex items-center rounded-xl p-1 text-xs" style={{ backgroundColor: 'var(--bg-subtle)' }}>
          {(['Auto', 'QQMusic', 'NetEaseMusic'] as PlayerMode[]).map((m) => {
            const active = state.settings.mode === m;
            const label = m === 'Auto' ? '自动' : m === 'QQMusic' ? 'QQ 音乐' : '网易云';
            return (
              <button
                key={m}
                onClick={() => onModeChange(m)}
                className="rounded-lg px-3 py-1 font-medium cursor-pointer"
                style={{
                  backgroundColor: active ? 'var(--bg-surface)' : 'transparent',
                  color: active ? 'var(--ink-primary)' : 'var(--ink-secondary)',
                  boxShadow: active ? '0 1px 2px rgba(0,0,0,0.08)' : 'none',
                }}
              >
                {label}
              </button>
            );
          })}
        </div>

        {/* Lyrics Sync Offset Stepper */}
        <div className="flex items-center gap-1.5">
          <Clock className="h-3.5 w-3.5" style={{ color: 'var(--ink-muted)' }} />
          <span className="text-xs" style={{ color: 'var(--ink-secondary)' }}>歌词偏移</span>
          <div className="flex items-center rounded-xl p-0.5" style={{ backgroundColor: 'var(--bg-subtle)' }}>
            <button
              onClick={() => onOffsetDelta(-100)}
              title="提前 100 ms"
              className="rounded-lg p-1.5 hover:opacity-80 cursor-pointer"
              style={{ color: 'var(--ink-primary)' }}
            >
              <Minus className="h-3.5 w-3.5" />
            </button>
            <button
              onClick={onOffsetReset}
              title="点击归零（负值提前，正值延后）"
              className="min-w-[66px] px-1.5 text-center font-mono-num text-xs font-medium cursor-pointer"
              style={{
                color: state.settings.offsetMs === 0 ? 'var(--ink-secondary)' : 'var(--accent)',
              }}
            >
              {state.settings.offsetMs > 0 ? `+${state.settings.offsetMs}` : state.settings.offsetMs} ms
            </button>
            <button
              onClick={() => onOffsetDelta(100)}
              title="延后 100 ms"
              className="rounded-lg p-1.5 hover:opacity-80 cursor-pointer"
              style={{ color: 'var(--ink-primary)' }}
            >
              <Plus className="h-3.5 w-3.5" />
            </button>
          </div>
        </div>
      </div>
    </div>
  );
}
