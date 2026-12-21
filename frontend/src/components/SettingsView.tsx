import { FolderOpen, Monitor, Moon, Shield, Sun, Terminal, Trash2 } from 'lucide-react';
import type { AppSettings, AppState, ThemePreference } from '../types';

interface Props {
  state: AppState;
  onPatchSettings: (patch: Partial<AppSettings>, toastMsg?: string) => Promise<void>;
  onClearLogs: () => Promise<void>;
  onOpenLogsFolder: () => Promise<void>;
}

export function SettingsView({ state, onPatchSettings, onClearLogs, onOpenLogsFolder }: Props) {
  const { settings, diagnostics } = state;

  return (
    <div className="flex h-full flex-col gap-4 overflow-y-auto pr-1">
      <div>
        <h1 className="text-lg font-semibold">设置与诊断</h1>
        <p className="text-xs" style={{ color: 'var(--ink-secondary)' }}>
          所有更改自动保存到本地配置并实时生效，无需手动点击保存
        </p>
      </div>

      {/* Appearance & Display */}
      <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
        {/* Appearance & System */}
        <div
          className="space-y-4 rounded-2xl p-4"
          style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border-hairline)' }}
        >
          <h2 className="text-sm font-semibold">外观与启动</h2>

          {/* Theme switcher */}
          <div className="space-y-1.5">
            <span className="text-xs" style={{ color: 'var(--ink-secondary)' }}>界面主题</span>
            <div className="grid grid-cols-3 gap-1.5 rounded-xl p-1" style={{ backgroundColor: 'var(--bg-subtle)' }}>
              {(
                [
                  { id: 'system', label: '跟随系统', icon: Monitor },
                  { id: 'light', label: '浅色', icon: Sun },
                  { id: 'dark', label: '深色', icon: Moon },
                ] as { id: ThemePreference; label: string; icon: any }[]
              ).map(({ id, label, icon: Icon }) => {
                const active = settings.themePreference === id;
                return (
                  <button
                    key={id}
                    onClick={() => void onPatchSettings({ themePreference: id })}
                    className="flex items-center justify-center gap-1.5 rounded-lg py-1.5 text-xs font-medium cursor-pointer"
                    style={{
                      backgroundColor: active ? 'var(--bg-surface)' : 'transparent',
                      color: active ? 'var(--ink-primary)' : 'var(--ink-secondary)',
                    }}
                  >
                    <Icon className="h-3.5 w-3.5" />
                    <span>{label}</span>
                  </button>
                );
              })}
            </div>
          </div>

          <ToggleItem
            title="打开应用后自动开始同步"
            desc="启动 PixelLyrics 时自动跟随播放器并推送歌词"
            checked={settings.autoRun}
            onChange={(v) => void onPatchSettings({ autoRun: v }, v ? '已开启启动自动同步' : '已关闭启动自动同步')}
          />

          <ToggleItem
            title="Windows 登录后启动到托盘"
            desc="开机后台静默常驻，配合自动运行实现无感使用"
            checked={settings.loginStartup}
            onChange={(v) => void onPatchSettings({ loginStartup: v }, v ? '已添加开机自启' : '已移除开机自启')}
          />

          <ToggleItem
            title="跨平台自动兜底（QQ ↔ 网易云 → LRCLIB）"
            desc="主平台无结果、无明文歌词或无时间轴时，自动按序尝试另一国内平台与开源 LRCLIB 词库"
            checked={settings.crossPlatformFallback}
            onChange={(v) => void onPatchSettings({ crossPlatformFallback: v })}
          />
        </div>

        {/* PixelBar Display & Song Theme */}
        <div
          className="space-y-4 rounded-2xl p-4"
          style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border-hairline)' }}
        >
          <h2 className="text-sm font-semibold">点阵屏与随歌配色</h2>

          <ToggleItem
            title="根据歌名自动设计屏幕颜色与动效"
            desc={`切歌瞬间匹配专属屏色与机身氛围灯（一首歌一个方案，已固定 ${settings.savedThemeCount} 首）`}
            checked={settings.autoSongTheme}
            onChange={(v) => void onPatchSettings({ autoSongTheme: v })}
          />

          <ToggleItem
            title="超长「歌名 - 歌手」自动平滑滚动"
            desc="短歌名静态居中，超出点阵宽度的长歌名启用硬件平滑左滚"
            checked={settings.scrollLongTitle}
            onChange={(v) => void onPatchSettings({ scrollLongTitle: v })}
          />

          <SliderItem
            label="点阵屏单屏宽度阈值"
            valueText={`${settings.displayWidthUnits} 单位（约 ${Math.floor(settings.displayWidthUnits / 2)} 汉字）`}
            min={8}
            max={64}
            step={2}
            value={settings.displayWidthUnits}
            onChange={(v) => void onPatchSettings({ displayWidthUnits: v })}
          />
        </div>
      </div>

      {/* Clock, Timing & Privacy */}
      <div className="grid grid-cols-1 gap-4 md:grid-cols-2">
        <div
          className="space-y-4 rounded-2xl p-4"
          style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border-hairline)' }}
        >
          <h2 className="text-sm font-semibold">空闲回钟与轮询微调</h2>

          <ToggleItem
            title="空闲自动切回时钟"
            desc="无歌词或停止播放持续一段时间后，自动切换到所选时钟样式"
            checked={settings.idleClockEnabled}
            onChange={(v) => void onPatchSettings({ idleClockEnabled: v })}
          />

          <SliderItem
            label="空闲等待时间"
            valueText={`${Math.round(settings.idleClockDelayMs / 1000)} 秒`}
            min={1000}
            max={60000}
            step={1000}
            value={settings.idleClockDelayMs}
            onChange={(v) => void onPatchSettings({ idleClockDelayMs: v })}
          />

          <SliderItem
            label="切歌稳定防抖"
            valueText={`${settings.trackSettleMs} ms`}
            min={200}
            max={3000}
            step={100}
            value={settings.trackSettleMs}
            onChange={(v) => void onPatchSettings({ trackSettleMs: v })}
          />
        </div>

        <div
          className="space-y-3 rounded-2xl p-4"
          style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border-hairline)' }}
        >
          <div className="flex items-center gap-2">
            <Shield className="h-4 w-4" style={{ color: 'var(--accent)' }} />
            <h2 className="text-sm font-semibold">隐私与授权状态</h2>
          </div>

          <p className="text-xs leading-relaxed" style={{ color: 'var(--ink-secondary)' }}>
            PixelLyrics 仅在内存中保存当前歌曲歌词，绝不向日志或磁盘写入歌词正文。配置文件存放在用户目录，避免 Program Files 权限冲突。
          </p>

          <div
            className="rounded-xl p-3 text-xs space-y-1.5 font-mono-num"
            style={{ backgroundColor: 'var(--bg-chassis)', border: '1px solid var(--border-hairline)' }}
          >
            <div className="flex justify-between">
              <span style={{ color: 'var(--ink-muted)' }}>会话 ID</span>
              <span>{diagnostics.runId}</span>
            </div>
            <div className="flex justify-between">
              <span style={{ color: 'var(--ink-muted)' }}>配置热更新版本</span>
              <span>v{diagnostics.parameterVersion}</span>
            </div>
            <div className="truncate text-[11px]" style={{ color: 'var(--ink-muted)' }} title={diagnostics.settingsPath}>
              配置路径: {diagnostics.settingsPath}
            </div>
          </div>

          <div className="flex items-center justify-between pt-1">
            <span className="text-xs" style={{ color: 'var(--ink-secondary)' }}>
              联网与 USB 输出授权：{settings.authorized ? '已授权' : '未授权'}
            </span>
            <button
              onClick={() =>
                void onPatchSettings(
                  { authorized: !settings.authorized },
                  settings.authorized ? '已撤销联网与 USB 授权' : '已重新开启授权',
                )
              }
              className="rounded-lg px-3 py-1.5 text-xs font-medium cursor-pointer"
              style={{ backgroundColor: 'var(--bg-subtle)', color: 'var(--ink-primary)' }}
            >
              {settings.authorized ? '撤销授权' : '恢复授权'}
            </button>
          </div>
        </div>
      </div>

      {/* Safe Logs */}
      <div
        className="flex flex-col rounded-2xl p-4"
        style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border-hairline)' }}
      >
        <div className="mb-2.5 flex items-center justify-between">
          <div className="flex items-center gap-2">
            <Terminal className="h-4 w-4" style={{ color: 'var(--accent)' }} />
            <h2 className="text-sm font-semibold">脱敏安全日志</h2>
            <span className="font-mono-num text-[11px]" style={{ color: 'var(--ink-muted)' }}>
              ({diagnostics.logs.length})
            </span>
          </div>
          <div className="flex items-center gap-2">
            <button
              onClick={() => void onOpenLogsFolder()}
              className="flex items-center gap-1 rounded-lg px-2.5 py-1 text-xs cursor-pointer"
              style={{ backgroundColor: 'var(--bg-subtle)', color: 'var(--ink-secondary)' }}
            >
              <FolderOpen className="h-3.5 w-3.5" />
              <span>打开日志目录</span>
            </button>
            <button
              onClick={() => void onClearLogs()}
              className="flex items-center gap-1 rounded-lg px-2.5 py-1 text-xs cursor-pointer"
              style={{ backgroundColor: 'var(--bg-subtle)', color: 'var(--ink-secondary)' }}
            >
              <Trash2 className="h-3.5 w-3.5" />
              <span>清空</span>
            </button>
          </div>
        </div>
        <div
          className="h-40 overflow-y-auto rounded-xl p-3 font-mono-num text-[11px] leading-relaxed select-text"
          style={{ backgroundColor: 'var(--bg-chassis)', color: 'var(--ink-secondary)', border: '1px solid var(--border-hairline)' }}
        >
          {diagnostics.logs.length === 0 ? (
            <span style={{ color: 'var(--ink-muted)' }}>暂无运行日志…</span>
          ) : (
            diagnostics.logs.map((line, i) => (
              <div key={i} className="break-all">
                {line}
              </div>
            ))
          )}
        </div>
      </div>
    </div>
  );
}

function ToggleItem({
  title,
  desc,
  checked,
  onChange,
}: {
  title: string;
  desc: string;
  checked: boolean;
  onChange: (val: boolean) => void;
}) {
  return (
    <label className="flex items-start justify-between gap-3 cursor-pointer">
      <div className="min-w-0">
        <p className="text-xs font-medium">{title}</p>
        <p className="mt-0.5 text-[11px]" style={{ color: 'var(--ink-muted)' }}>{desc}</p>
      </div>
      <button
        type="button"
        role="switch"
        aria-checked={checked}
        onClick={() => onChange(!checked)}
        className="relative mt-0.5 h-5 w-9 shrink-0 rounded-full transition-colors cursor-pointer"
        style={{ backgroundColor: checked ? 'var(--accent)' : 'var(--border-strong)' }}
      >
        <span
          className="block h-3.5 w-3.5 rounded-full bg-white shadow transition-transform"
          style={{ transform: checked ? 'translateX(18px)' : 'translateX(3px)' }}
        />
      </button>
    </label>
  );
}

function SliderItem({
  label,
  valueText,
  min,
  max,
  step,
  value,
  onChange,
}: {
  label: string;
  valueText: string;
  min: number;
  max: number;
  step: number;
  value: number;
  onChange: (val: number) => void;
}) {
  return (
    <div className="space-y-1.5">
      <div className="flex items-center justify-between text-xs">
        <span style={{ color: 'var(--ink-secondary)' }}>{label}</span>
        <span className="font-mono-num text-[11px] font-medium">{valueText}</span>
      </div>
      <input
        type="range"
        min={min}
        max={max}
        step={step}
        value={value}
        onChange={(e) => onChange(Number(e.target.value))}
        className="hw-slider w-full"
      />
    </div>
  );
}
