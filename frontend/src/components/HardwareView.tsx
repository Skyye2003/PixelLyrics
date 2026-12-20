import { useState } from 'react';
import {
  Activity,
  CheckCircle2,
  Clock,
  Eraser,
  Lightbulb,
  Palette,
  RefreshCw,
  Send,
  Sparkles,
  Usb,
  WifiOff,
} from 'lucide-react';
import type { AppState } from '../types';

interface Props {
  state: AppState;
  onHardware: (payload: Record<string, unknown>, toastMsg?: string) => Promise<void>;
}

const CLOCK_STYLES = [
  { id: 1, name: '经典数字', desc: '极简大字号' },
  { id: 2, name: '点阵像素', desc: '复古方格时钟' },
  { id: 3, name: '细线现代', desc: '轻盈细体' },
  { id: 4, name: '双行日历', desc: '时间与日期' },
  { id: 5, name: '复古电子', desc: '七段管质感' },
  { id: 6, name: '圆润霓虹', desc: '柔和弧边' },
  { id: 7, name: '像素胶囊', desc: '高对比方框' },
  { id: 8, name: '紧凑极简', desc: '留白平衡' },
  { id: 9, name: '桌面律动', desc: '点缀动效' },
  { id: 10, name: '深夜暗光', desc: '低扰阅读' },
  { id: 11, name: '宽幅时钟', desc: '全屏铺满' },
];

const COLOR_SWATCHES = [
  { name: '暖琥珀', hex: '#FF9F43' },
  { name: '纯白', hex: '#F4F4F5' },
  { name: '冰川蓝', hex: '#38BDF8' },
  { name: '薄荷绿', hex: '#34D399' },
  { name: '珊瑚红', hex: '#FB7185' },
  { name: '暖金', hex: '#FACC15' },
  { name: '霓虹紫', hex: '#A78BFA' },
];

const LIGHT_MODES = [
  { id: 1, name: '呼吸', hasSpeed: true },
  { id: 2, name: '流彩', hasSpeed: true },
  { id: 3, name: '纯色常亮', hasSpeed: false },
  { id: 4, name: '涟漪', hasSpeed: false },
  { id: 5, name: '流光', hasSpeed: false },
  { id: 6, name: '幻影', hasSpeed: false },
];

export function HardwareView({ state, onHardware }: Props) {
  const [busy, setBusy] = useState<string | null>(null);
  const { device, settings } = state;

  async function exec(key: string, payload: Record<string, unknown>, msg?: string) {
    setBusy(key);
    try {
      await onHardware(payload, msg);
    } finally {
      setBusy(null);
    }
  }

  const currentLightMeta = LIGHT_MODES.find((m) => m.id === settings.lightMode) ?? LIGHT_MODES[2];

  return (
    <div className="flex h-full flex-col gap-4 overflow-y-auto pr-1">
      <div>
        <h1 className="text-lg font-semibold">音响与灯效</h1>
        <p className="text-xs" style={{ color: 'var(--ink-secondary)' }}>
          管理漫步者 Halo PixelBar 的 USB HID 连接诊断、时钟样式、像素屏文字颜色与氛围灯效
        </p>
      </div>

      {/* Hardware Connection & Diagnostics Card */}
      <div
        className="rounded-2xl p-4"
        style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border-hairline)' }}
      >
        <div className="flex flex-wrap items-start justify-between gap-4">
          <div className="flex items-start gap-3 min-w-0 flex-1">
            <div
              className="mt-0.5 flex h-10 w-10 shrink-0 items-center justify-center rounded-xl"
              style={{
                backgroundColor: device.connected ? 'rgba(16,185,129,0.14)' : 'rgba(245,158,11,0.14)',
                color: device.connected ? 'var(--ok)' : 'var(--warn)',
              }}
            >
              {device.connected ? <CheckCircle2 className="h-5 w-5" /> : <WifiOff className="h-5 w-5" />}
            </div>
            <div className="min-w-0">
              <div className="flex items-center gap-2">
                <h2 className="text-sm font-semibold">{device.status}</h2>
                <span
                  className="rounded-md px-2 py-0.5 font-mono-num text-[11px]"
                  style={{ backgroundColor: 'var(--bg-subtle)', color: 'var(--ink-secondary)' }}
                >
                  VID 2D99 · PID A106
                </span>
              </div>
              <p className="mt-1 text-xs leading-relaxed" style={{ color: 'var(--ink-secondary)' }}>
                {device.detail}
              </p>
              <div className="mt-2 flex flex-wrap gap-x-4 gap-y-1 font-mono-num text-[11px]" style={{ color: 'var(--ink-muted)' }}>
                <span>已写入 {device.successfulWrites} 次</span>
                <span>连续失败 {device.consecutiveFailures} 次</span>
                <span>HID 端点 {device.endpointCount}</span>
                {device.lastError && <span style={{ color: 'var(--danger)' }}>最近异常: {device.lastError}</span>}
              </div>
            </div>
          </div>

          {/* Quick Hardware Actions */}
          <div className="flex flex-wrap items-center gap-2">
            <button
              disabled={busy !== null}
              onClick={() => void exec('reconnect', { kind: 'reconnect' }, '已触发重新扫描 USB 音响')}
              className="flex items-center gap-1.5 rounded-xl px-3 py-2 text-xs font-medium cursor-pointer disabled:opacity-50"
              style={{ backgroundColor: 'var(--bg-subtle)', color: 'var(--ink-primary)' }}
            >
              <RefreshCw className={`h-3.5 w-3.5 ${busy === 'reconnect' ? 'animate-spin' : ''}`} />
              <span>重新扫描</span>
            </button>
            <button
              disabled={!device.connected || busy !== null}
              onClick={() => void exec('test', { kind: 'testScreen' }, '已发送测试文字到像素屏')}
              className="flex items-center gap-1.5 rounded-xl px-3 py-2 text-xs font-medium cursor-pointer disabled:opacity-40"
              style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-ink)' }}
            >
              <Send className="h-3.5 w-3.5" />
              <span>测试屏幕</span>
            </button>
            <button
              disabled={!device.connected || busy !== null}
              onClick={() => void exec('clear', { kind: 'clearScreen' }, '已发送清屏指令')}
              className="flex items-center gap-1.5 rounded-xl px-3 py-2 text-xs font-medium cursor-pointer disabled:opacity-40"
              style={{ backgroundColor: 'var(--bg-subtle)', color: 'var(--ink-primary)' }}
            >
              <Eraser className="h-3.5 w-3.5" />
              <span>清屏</span>
            </button>
            <button
              disabled={!device.connected || busy !== null}
              onClick={() => void exec('spectrum', { kind: 'showSpectrum', style: 1 }, '已切换至频谱模式')}
              className="flex items-center gap-1.5 rounded-xl px-3 py-2 text-xs font-medium cursor-pointer disabled:opacity-40"
              style={{ backgroundColor: 'var(--bg-subtle)', color: 'var(--ink-primary)' }}
            >
              <Activity className="h-3.5 w-3.5" />
              <span>频谱</span>
            </button>
          </div>
        </div>

        {/* Troubleshooting checklist when disconnected */}
        {!device.connected && (
          <div
            className="mt-3.5 grid grid-cols-1 gap-2 rounded-xl p-3 text-xs sm:grid-cols-3"
            style={{ backgroundColor: 'var(--bg-chassis)', border: '1px solid var(--border-hairline)' }}
          >
            <div className="flex items-start gap-2">
              <Usb className="mt-0.5 h-3.5 w-3.5 shrink-0" style={{ color: 'var(--accent)' }} />
              <div>
                <p className="font-medium">确认切到 USB 模式</p>
                <p className="mt-0.5 text-[11px]" style={{ color: 'var(--ink-secondary)' }}>
                  蓝牙模式下音响会关闭 USB HID 接口，需按音响切换键切回 USB 声卡模式
                </p>
              </div>
            </div>
            <div className="flex items-start gap-2">
              <Sparkles className="mt-0.5 h-3.5 w-3.5 shrink-0" style={{ color: 'var(--accent)' }} />
              <div>
                <p className="font-medium">避免官方软件抢占</p>
                <p className="mt-0.5 text-[11px]" style={{ color: 'var(--ink-secondary)' }}>
                  同时开启漫步者 TempoHub 可能导致 HID 写入冲突或屏幕闪烁，建议先退出 TempoHub
                </p>
              </div>
            </div>
            <div className="flex items-start gap-2">
              <RefreshCw className="mt-0.5 h-3.5 w-3.5 shrink-0" style={{ color: 'var(--accent)' }} />
              <div>
                <p className="font-medium">检查数据线与供电</p>
                <p className="mt-0.5 text-[11px]" style={{ color: 'var(--ink-secondary)' }}>
                  请使用支持数据传输的 USB-C 线直连主板接口，并点击上方「重新扫描」
                </p>
              </div>
            </div>
          </div>
        )}
      </div>

      {/* Clock Styles 1-11 Visual Gallery */}
      <div
        className="rounded-2xl p-4"
        style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border-hairline)' }}
      >
        <div className="mb-3 flex items-center justify-between">
          <div className="flex items-center gap-2">
            <Clock className="h-4 w-4" style={{ color: 'var(--accent)' }} />
            <h2 className="text-sm font-semibold">时钟样式（1–11）</h2>
          </div>
          <span className="text-xs" style={{ color: 'var(--ink-muted)' }}>
            点击即切换并保存为空闲/停止默认样式
          </span>
        </div>

        <div className="grid grid-cols-3 gap-2 sm:grid-cols-4 md:grid-cols-6">
          {CLOCK_STYLES.map((c) => {
            const active = settings.clockStyle === c.id;
            return (
              <button
                key={c.id}
                onClick={() => void exec(`clock-${c.id}`, { kind: 'showClock', style: c.id }, `已切换至时钟样式 ${c.id}（${c.name}）`)}
                className="flex flex-col items-start rounded-xl p-2.5 text-left transition-all cursor-pointer"
                style={{
                  backgroundColor: active ? 'var(--accent-soft)' : 'var(--bg-chassis)',
                  border: active ? '1px solid var(--accent)' : '1px solid var(--border-hairline)',
                }}
              >
                <div className="mb-1.5 flex w-full items-center justify-between rounded-md bg-[#0a0b0e] px-2 py-1.5 font-mono-num text-[11px] font-bold"
                     style={{ color: settings.screenColorHex }}>
                  <span>12:00</span>
                  <span className="text-[9px] opacity-60">#{c.id}</span>
                </div>
                <span className="text-xs font-medium">{c.name}</span>
                <span className="text-[10px]" style={{ color: 'var(--ink-muted)' }}>{c.desc}</span>
              </button>
            );
          })}
        </div>
      </div>

      {/* Screen Color & Atmosphere RGB Light */}
      <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
        {/* Screen Color */}
        <div
          className="rounded-2xl p-4"
          style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border-hairline)' }}
        >
          <div className="mb-3 flex items-center justify-between">
            <div className="flex items-center gap-2">
              <Palette className="h-4 w-4" style={{ color: 'var(--accent)' }} />
              <h2 className="text-sm font-semibold">像素屏文字颜色</h2>
            </div>
            <span className="font-mono-num text-xs" style={{ color: 'var(--ink-secondary)' }}>
              {settings.screenColorHex}
            </span>
          </div>

          <div className="flex flex-wrap items-center gap-2">
            {COLOR_SWATCHES.map((sw) => {
              const active = settings.screenColorHex.toUpperCase() === sw.hex;
              return (
                <button
                  key={sw.hex}
                  title={sw.name}
                  onClick={() =>
                    void exec(
                      'screenColor',
                      { kind: 'setScreenColor', colorHex: sw.hex, syncAtmosphere: settings.syncAtmosphereLight },
                      `屏幕颜色已切换为${sw.name}`,
                    )
                  }
                  className="h-8 w-8 rounded-full transition-transform hover:scale-110 cursor-pointer"
                  style={{
                    backgroundColor: sw.hex,
                    boxShadow: active ? `0 0 0 2px var(--bg-surface), 0 0 0 4px var(--accent)` : 'inset 0 0 0 1px rgba(0,0,0,0.18)',
                  }}
                />
              );
            })}
            <label
              title="自定义颜色"
              className="flex h-8 cursor-pointer items-center gap-1.5 rounded-full px-2.5 text-[11px] font-medium"
              style={{ backgroundColor: 'var(--bg-subtle)', color: 'var(--ink-secondary)' }}
            >
              <span>自选</span>
              <input
                type="color"
                value={settings.screenColorHex}
                onChange={(e) =>
                  void exec('screenColor', {
                    kind: 'setScreenColor',
                    colorHex: e.target.value.toUpperCase(),
                    syncAtmosphere: settings.syncAtmosphereLight,
                  })
                }
                className="h-4 w-4 cursor-pointer border-0 bg-transparent p-0"
              />
            </label>
          </div>

          <label className="mt-3.5 flex items-center justify-between text-xs cursor-pointer">
            <span style={{ color: 'var(--ink-secondary)' }}>切换屏幕颜色时同步氛围灯</span>
            <input
              type="checkbox"
              checked={settings.syncAtmosphereLight}
              onChange={(e) =>
                void exec('screenColor', {
                  kind: 'setScreenColor',
                  colorHex: settings.screenColorHex,
                  syncAtmosphere: e.target.checked,
                })
              }
              className="h-4 w-4 accent-[var(--accent)]"
            />
          </label>
        </div>

        {/* Atmosphere RGB Light */}
        <div
          className="rounded-2xl p-4"
          style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border-hairline)' }}
        >
          <div className="mb-3 flex items-center justify-between">
            <div className="flex items-center gap-2">
              <Lightbulb className="h-4 w-4" style={{ color: 'var(--accent)' }} />
              <h2 className="text-sm font-semibold">氛围灯效</h2>
            </div>
            <span className="font-mono-num text-xs" style={{ color: 'var(--ink-secondary)' }}>
              {currentLightMeta.name}
            </span>
          </div>

          <div className="grid grid-cols-3 gap-1.5">
            {LIGHT_MODES.map((m) => {
              const active = settings.lightMode === m.id;
              return (
                <button
                  key={m.id}
                  onClick={() =>
                    void exec(
                      `light-${m.id}`,
                      {
                        kind: 'setLight',
                        lightMode: m.id,
                        colorHex: settings.lightColorHex,
                        lightSpeed: settings.lightSpeed,
                      },
                      `氛围灯已切换为「${m.name}」`,
                    )
                  }
                  className="rounded-lg px-2.5 py-1.5 text-xs font-medium transition-colors cursor-pointer"
                  style={{
                    backgroundColor: active ? 'var(--accent)' : 'var(--bg-chassis)',
                    color: active ? 'var(--accent-ink)' : 'var(--ink-secondary)',
                    border: active ? 'none' : '1px solid var(--border-hairline)',
                  }}
                >
                  {m.name}
                </button>
              );
            })}
          </div>

          <div className="mt-3 flex items-center justify-between gap-3">
            <div className="flex items-center gap-1.5">
              {COLOR_SWATCHES.slice(0, 5).map((sw) => (
                <button
                  key={sw.hex}
                  title={`氛围灯颜色：${sw.name}`}
                  aria-label={`氛围灯颜色：${sw.name}`}
                  onClick={() =>
                    void exec('lightColor', {
                      kind: 'setLight',
                      lightMode: settings.lightMode,
                      colorHex: sw.hex,
                      lightSpeed: settings.lightSpeed,
                    })
                  }
                  className="h-5 w-5 rounded-full cursor-pointer"
                  style={{
                    backgroundColor: sw.hex,
                    boxShadow:
                      settings.lightColorHex.toUpperCase() === sw.hex
                        ? `0 0 0 2px var(--bg-surface), 0 0 0 3.5px var(--accent)`
                        : 'none',
                  }}
                />
              ))}
            </div>
            {currentLightMeta.hasSpeed && (
              <div className="flex items-center gap-2 text-xs">
                <span style={{ color: 'var(--ink-secondary)' }}>速度</span>
                <input
                  type="range"
                  min={1}
                  max={16}
                  value={settings.lightSpeed}
                  onChange={(e) =>
                    void exec('lightSpeed', {
                      kind: 'setLight',
                      lightMode: settings.lightMode,
                      colorHex: settings.lightColorHex,
                      lightSpeed: Number(e.target.value),
                    })
                  }
                  className="hw-slider w-20"
                />
                <span className="w-5 text-right font-mono-num text-[11px]" style={{ color: 'var(--ink-muted)' }}>
                  {settings.lightSpeed}
                </span>
              </div>
            )}
          </div>
        </div>
      </div>
    </div>
  );
}
