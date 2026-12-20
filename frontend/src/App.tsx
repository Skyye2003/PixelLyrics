import { useEffect, useState } from 'react';
import {
  Disc3,
  History,
  LogOut,
  Moon,
  Power,
  Sliders,
  Speaker,
  Sun,
} from 'lucide-react';
import { bridge } from './bridge';
import type { AppSettings, AppState, NavTab, PlayerMode } from './types';
import { ConsoleView } from './components/ConsoleView';
import { HistoryView } from './components/HistoryView';
import { HardwareView } from './components/HardwareView';
import { SettingsView } from './components/SettingsView';
import { SourceDrawer } from './components/SourceDrawer';

const NAV_ITEMS: { id: NavTab; label: string; icon: typeof Disc3 }[] = [
  { id: 'console', label: '控制台', icon: Disc3 },
  { id: 'sources', label: '歌词源与历史', icon: History },
  { id: 'hardware', label: '音响与灯效', icon: Speaker },
  { id: 'settings', label: '设置与诊断', icon: Sliders },
];

export function App() {
  const [state, setState] = useState<AppState>(bridge.currentState);
  const [activeTab, setActiveTab] = useState<NavTab>('console');
  const [drawerOpen, setDrawerOpen] = useState(false);
  const [toast, setToast] = useState<string | null>(null);

  useEffect(() => {
    const unsubState = bridge.subscribe(setState);
    const unsubEvent = bridge.onEvent((name) => {
      if (name === 'openSourcePicker') {
        setActiveTab('console');
        setDrawerOpen(true);
      }
    });
    return () => {
      unsubState();
      unsubEvent();
    };
  }, []);

  const isDark =
    state.settings.themePreference === 'dark' ||
    (state.settings.themePreference === 'system' && state.settings.systemTheme === 'dark');

  useEffect(() => {
    document.documentElement.classList.toggle('dark', isDark);
  }, [isDark]);

  function showToast(msg: string) {
    setToast(msg);
    window.clearTimeout((showToast as any)._t);
    (showToast as any)._t = window.setTimeout(() => setToast(null), 2600);
  }

  async function patchSettings(patch: Partial<AppSettings>, msg?: string) {
    try {
      await bridge.invoke('updateSettings', patch);
      if (msg) showToast(msg);
    } catch (e: any) {
      showToast(e?.message || '保存设置失败');
    }
  }

  async function handleStart(authorize = false) {
    try {
      await bridge.invoke('start', { authorize });
      showToast('已开始同步歌词');
    } catch (e: any) {
      showToast(e?.message || '启动失败');
    }
  }

  async function handleStop() {
    try {
      await bridge.invoke('stop');
      showToast('已停止同步并尝试切回时钟');
    } catch (e: any) {
      showToast(e?.message || '停止失败');
    }
  }

  async function handleHardware(payload: Record<string, unknown>, msg?: string) {
    try {
      const res = await bridge.invoke<{ ok: boolean }>('hardware', payload);
      if (res.ok) {
        if (msg) showToast(msg);
      } else {
        showToast('未能发送到音响，请检查 USB 连接状态');
      }
    } catch (e: any) {
      showToast(e?.message || '硬件指令失败');
    }
  }

  function handleOffsetDelta(delta: number) {
    const next = Math.max(-5000, Math.min(5000, state.settings.offsetMs + delta));
    void patchSettings({ offsetMs: next });
  }

  function handleModeChange(mode: PlayerMode) {
    void patchSettings({ mode }, `播放器模式：${mode === 'Auto' ? '自动识别' : mode === 'QQMusic' ? 'QQ 音乐' : '网易云音乐'}`);
  }

  async function handleRerollTheme() {
    try {
      const res = await bridge.invoke<{ theme?: { label: string } }>('rerollSongTheme');
      showToast(`已切换为「${res?.theme?.label ?? '新灵感'}」并记住这首歌`);
    } catch (e: any) {
      showToast(e?.message || '切换灵感失败');
    }
  }

  async function handleSaveSongTheme(payload: {
    screenColorHex: string;
    lightColorHex: string;
    lightMode: number;
    lightSpeed: number;
    label?: string;
  }) {
    try {
      await bridge.invoke('saveSongTheme', payload);
      showToast('已应用并记住这首歌的专属颜色与动效');
    } catch (e: any) {
      showToast(e?.message || '保存歌曲方案失败');
    }
  }

  async function handleResetSongTheme() {
    try {
      await bridge.invoke('resetSongTheme');
      showToast('已恢复这首歌的自动意象方案');
    } catch (e: any) {
      showToast(e?.message || '恢复失败');
    }
  }

  const brandLedColor =
    state.settings.autoSongTheme && state.activeSongTheme
      ? state.activeSongTheme.screenColorHex
      : state.settings.screenColorHex;

  return (
    <div className="flex h-screen w-screen overflow-hidden" style={{ backgroundColor: 'var(--bg-chassis)' }}>
      {/* Left Narrow Hardware Navigation Rail */}
      <aside
        className="flex w-[204px] shrink-0 flex-col justify-between p-3.5"
        style={{
          backgroundColor: 'var(--bg-surface)',
          borderRight: '1px solid var(--border-hairline)',
        }}
      >
        <div>
          {/* Brand Mark (matches unified obsidian + warm amber AppIcon) */}
          <div className="mb-5 flex items-center gap-2.5 px-2 pt-1">
            <div
              className="relative flex h-9 w-9 flex-col items-center justify-center rounded-[10px] bg-[#0d0e11] p-1.5 shadow-inner"
              style={{ border: '1px solid #2b303a' }}
            >
              <div className="grid h-5 w-5 grid-cols-3 gap-[2.5px]">
                {[1, 1, 0, 1, 0, 1, 1, 1, 0].map((lit, idx) => (
                  <span
                    key={idx}
                    className="rounded-full transition-colors duration-300"
                    style={{
                      backgroundColor: lit ? brandLedColor : '#282d38',
                      boxShadow: lit ? `0 0 4px ${brandLedColor}88` : 'none',
                    }}
                  />
                ))}
              </div>
              <span
                className="mt-[2.5px] h-[2px] w-3.5 rounded-full transition-colors duration-300"
                style={{ backgroundColor: brandLedColor }}
              />
            </div>
            <div>
              <div className="text-sm font-semibold tracking-tight leading-none">PixelLyrics</div>
              <div className="mt-1 font-mono-num text-[10px]" style={{ color: 'var(--ink-muted)' }}>
                HALO PIXELBAR
              </div>
            </div>
          </div>

          {/* Nav Links */}
          <nav className="space-y-1">
            {NAV_ITEMS.map(({ id, label, icon: Icon }) => {
              const active = activeTab === id;
              const badge =
                id === 'hardware' && !state.device.connected
                  ? 'warn'
                  : id === 'console' && state.needsSource
                    ? 'accent'
                    : null;
              return (
                <button
                  key={id}
                  onClick={() => setActiveTab(id)}
                  className="flex w-full items-center justify-between rounded-xl px-3 py-2.5 text-xs font-medium cursor-pointer"
                  style={{
                    backgroundColor: active ? 'var(--bg-subtle)' : 'transparent',
                    color: active ? 'var(--ink-primary)' : 'var(--ink-secondary)',
                  }}
                >
                  <span className="flex items-center gap-2.5">
                    <Icon
                      className="h-4 w-4"
                      style={{ color: active ? 'var(--accent)' : 'var(--ink-muted)' }}
                    />
                    <span>{label}</span>
                  </span>
                  {badge && (
                    <span
                      className="h-2 w-2 rounded-full"
                      style={{ backgroundColor: badge === 'warn' ? 'var(--warn)' : 'var(--accent)' }}
                    />
                  )}
                </button>
              );
            })}
          </nav>
        </div>

        {/* Bottom Hardware Status Pill + Quick Utilities */}
        <div className="space-y-2">
          <button
            onClick={() => setActiveTab('hardware')}
            className="flex w-full items-center gap-2.5 rounded-xl px-3 py-2 text-left text-xs transition-colors cursor-pointer"
            style={{
              backgroundColor: 'var(--bg-chassis)',
              border: '1px solid var(--border-hairline)',
            }}
          >
            <span
              className="h-2 w-2 shrink-0 rounded-full"
              style={{
                backgroundColor: state.device.connected ? 'var(--ok)' : 'var(--warn)',
              }}
            />
            <div className="min-w-0">
              <div className="truncate font-medium">
                {state.device.connected ? '音响已连接' : '音响未连接'}
              </div>
              <div className="truncate text-[10px]" style={{ color: 'var(--ink-muted)' }}>
                {state.running ? state.display : '待机'}
              </div>
            </div>
          </button>

          <div className="flex items-center justify-between px-1 pt-1">
            <button
              title={isDark ? '切换浅色模式' : '切换深色模式'}
              onClick={() => void patchSettings({ themePreference: isDark ? 'light' : 'dark' })}
              className="rounded-lg p-2 transition-colors hover:opacity-80 cursor-pointer"
              style={{ color: 'var(--ink-secondary)' }}
            >
              {isDark ? <Sun className="h-4 w-4" /> : <Moon className="h-4 w-4" />}
            </button>
            <button
              title="缩到系统托盘"
              onClick={() => void bridge.invoke('minimizeToTray')}
              className="rounded-lg p-2 transition-colors hover:opacity-80 cursor-pointer"
              style={{ color: 'var(--ink-secondary)' }}
            >
              <LogOut className="h-4 w-4" />
            </button>
            <button
              title="退出 PixelLyrics"
              onClick={() => void bridge.invoke('exitApp')}
              className="rounded-lg p-2 transition-colors hover:opacity-80 cursor-pointer"
              style={{ color: 'var(--ink-secondary)' }}
            >
              <Power className="h-4 w-4" />
            </button>
          </div>
        </div>
      </aside>

      {/* Main Content Stage */}
      <main className="relative min-w-0 flex-1 overflow-hidden p-5">
        {activeTab === 'console' && (
          <ConsoleView
            state={state}
            onStart={handleStart}
            onStop={handleStop}
            onModeChange={handleModeChange}
            onPatchSettings={patchSettings}
            onOffsetDelta={handleOffsetDelta}
            onOffsetReset={() => void patchSettings({ offsetMs: 0 }, '时间偏移已归零')}
            onRecheck={() => void bridge.invoke('recheck').then(() => showToast('已触发重新核对曲目'))}
            onOpenSourceDrawer={() => setDrawerOpen(true)}
            onGoHardware={() => setActiveTab('hardware')}
            onRerollTheme={handleRerollTheme}
            onSaveSongTheme={handleSaveSongTheme}
            onResetSongTheme={handleResetSongTheme}
          />
        )}
        {activeTab === 'sources' && (
          <HistoryView
            onToast={showToast}
            canPickCurrent={Boolean(state.running && state.title)}
            onOpenCurrentPicker={() => setDrawerOpen(true)}
          />
        )}
        {activeTab === 'hardware' && <HardwareView state={state} onHardware={handleHardware} />}
        {activeTab === 'settings' && (
          <SettingsView
            state={state}
            onPatchSettings={patchSettings}
            onClearLogs={async () => {
              await bridge.invoke('clearLogs');
              showToast('已清空当前会话日志');
            }}
            onOpenLogsFolder={async () => {
              await bridge.invoke('openLogsFolder');
            }}
          />
        )}

        {/* Crisp Toast Pill */}
        {toast && (
          <div
            className="pointer-events-none fixed bottom-5 right-6 z-50 rounded-xl px-4 py-2 text-xs font-medium shadow-lg"
            style={{
              backgroundColor: 'var(--ink-primary)',
              color: 'var(--bg-surface)',
            }}
          >
            {toast}
          </div>
        )}
      </main>

      {/* Slide-over Source Picker Drawer */}
      <SourceDrawer
        open={drawerOpen}
        state={state}
        onClose={() => setDrawerOpen(false)}
        onToast={showToast}
      />
    </div>
  );
}
