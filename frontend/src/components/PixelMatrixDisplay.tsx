import { useEffect, useRef } from 'react';
import type { DeviceDiagnostics } from '../types';

interface Props {
  screenMode: 'idle' | 'title' | 'lyrics' | 'clock' | 'spectrum';
  frameText?: string | null;
  textEffect: 'static' | 'scroll';
  clockStyle: number;
  ledColor: string;
  ambientColor: string;
  ambientMode: number;
  device: DeviceDiagnostics;
  running: boolean;
  playback: string;
}

const COLS = 160;
const ROWS = 18;

const LIGHT_MODE_NAMES: Record<number, string> = {
  1: '呼吸灯',
  2: '流彩潮汐',
  3: '纯色常亮',
  4: '多彩涟漪',
  5: '流光溢彩',
  6: '动感幻影',
};

function parseHexRgb(hex: string): [number, number, number] {
  const clean = hex.replace('#', '');
  if (clean.length !== 6) return [255, 159, 67];
  return [
    parseInt(clean.slice(0, 2), 16),
    parseInt(clean.slice(2, 4), 16),
    parseInt(clean.slice(4, 6), 16),
  ];
}

export function PixelMatrixDisplay({
  screenMode,
  frameText,
  textEffect,
  clockStyle,
  ledColor,
  ambientColor,
  ambientMode,
  device,
  running,
  playback,
}: Props) {
  const canvasRef = useRef<HTMLCanvasElement | null>(null);
  const offscreenRef = useRef<HTMLCanvasElement | null>(null);

  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas) return;
    if (!offscreenRef.current) {
      offscreenRef.current = document.createElement('canvas');
      offscreenRef.current.width = COLS;
      offscreenRef.current.height = ROWS;
    }

    let animId = 0;
    const [r, g, b] = parseHexRgb(ledColor);

    const shouldAnimate =
      screenMode === 'clock' ||
      screenMode === 'spectrum' ||
      textEffect === 'scroll' ||
      !running;

    const draw = (time: number) => {
      const dpr = Math.min(window.devicePixelRatio || 1, 2);
      const rect = canvas.getBoundingClientRect();
      const width = Math.max(320, Math.floor(rect.width));
      const height = Math.max(96, Math.floor(rect.height));
      if (canvas.width !== Math.floor(width * dpr) || canvas.height !== Math.floor(height * dpr)) {
        canvas.width = Math.floor(width * dpr);
        canvas.height = Math.floor(height * dpr);
      }

      const ctx = canvas.getContext('2d');
      const off = offscreenRef.current!;
      const octx = off.getContext('2d', { willReadFrequently: true });
      if (!ctx || !octx) return;

      octx.clearRect(0, 0, COLS, ROWS);
      octx.fillStyle = '#ffffff';
      octx.textBaseline = 'middle';

      if (screenMode === 'spectrum') {
        const bars = 40;
        for (let i = 0; i < bars; i++) {
          const wave =
            Math.sin(time * 0.006 + i * 0.45) * 0.45 +
            Math.cos(time * 0.011 - i * 0.25) * 0.35 +
            0.5;
          const h = Math.max(2, Math.min(ROWS - 2, Math.round(wave * (ROWS - 3))));
          octx.fillRect(i * 4 + 1, ROWS - h - 1, 2, h);
        }
      } else if (screenMode === 'clock' || (!running && !frameText)) {
        const now = new Date();
        const hh = String(now.getHours()).padStart(2, '0');
        const mm = String(now.getMinutes()).padStart(2, '0');
        const sep = Math.floor(time / 500) % 2 === 0 ? ':' : ' ';
        octx.font = '700 15px "JetBrains Mono", "Consolas", monospace';
        octx.textAlign = 'center';
        octx.fillText(`${hh}${sep}${mm}`, COLS / 2, ROWS / 2 + 0.5);

        const pips = ((clockStyle - 1) % 5) + 1;
        for (let p = 0; p < pips; p++) {
          octx.fillRect(10 + p * 4, ROWS - 4, 2, 2);
          octx.fillRect(COLS - 12 - p * 4, ROWS - 4, 2, 2);
        }
      } else {
        const text = (frameText ?? '').trim() || (running ? 'WAITING' : 'PIXELLYRICS');
        const isAscii = /^[\x20-\x7E]+$/.test(text);
        octx.font = isAscii
          ? '700 13px "JetBrains Mono", "Consolas", monospace'
          : '400 13.5px "Microsoft YaHei UI", "PingFang SC", sans-serif';

        const measured = octx.measureText(text).width;
        if (textEffect === 'scroll' && measured > COLS - 12) {
          const gap = 36;
          const span = measured + gap;
          const offset = ((time * 0.018) % span);
          octx.textAlign = 'left';
          octx.fillText(text, COLS - offset, ROWS / 2 + 0.5);
          octx.fillText(text, COLS - offset + span, ROWS / 2 + 0.5);
        } else {
          octx.textAlign = 'center';
          octx.fillText(text, COLS / 2, ROWS / 2 + 0.5, COLS - 8);
        }
      }

      const pixels = octx.getImageData(0, 0, COLS, ROWS).data;

      ctx.save();
      ctx.scale(dpr, dpr);
      ctx.fillStyle = '#07080a';
      ctx.fillRect(0, 0, width, height);

      const padX = 14;
      const padY = 10;
      const cellW = (width - padX * 2) / COLS;
      const cellH = (height - padY * 2) / ROWS;
      const step = Math.min(cellW, cellH);
      const gridW = step * COLS;
      const gridH = step * ROWS;
      const startX = (width - gridW) / 2;
      const startY = (height - gridH) / 2;
      const radius = Math.max(1.15, step * 0.35);

      for (let y = 0; y < ROWS; y++) {
        for (let x = 0; x < COLS; x++) {
          const alpha = pixels[(y * COLS + x) * 4 + 3] / 255;
          const cx = startX + (x + 0.5) * step;
          const cy = startY + (y + 0.5) * step;

          if (alpha > 0.3) {
            const intensity = Math.min(1, 0.52 + alpha * 0.6);
            ctx.fillStyle = `rgba(${r}, ${g}, ${b}, ${(intensity * 0.25).toFixed(3)})`;
            ctx.beginPath();
            ctx.arc(cx, cy, radius * 1.8, 0, Math.PI * 2);
            ctx.fill();

            ctx.fillStyle = `rgba(${Math.min(255, r + 42)}, ${Math.min(255, g + 42)}, ${Math.min(255, b + 42)}, ${intensity.toFixed(3)})`;
            ctx.beginPath();
            ctx.arc(cx, cy, radius, 0, Math.PI * 2);
            ctx.fill();
          } else {
            ctx.fillStyle = 'rgba(255, 255, 255, 0.045)';
            ctx.beginPath();
            ctx.arc(cx, cy, radius * 0.72, 0, Math.PI * 2);
            ctx.fill();
          }
        }
      }

      ctx.restore();

      if (shouldAnimate) {
        animId = requestAnimationFrame(draw);
      }
    };

    animId = requestAnimationFrame(draw);
    return () => cancelAnimationFrame(animId);
  }, [screenMode, frameText, textEffect, clockStyle, ledColor, running]);

  const statusColor = device.connected
    ? '#34d399'
    : device.reasonCode === 'confirming' || device.reasonCode === 'backoff' || device.reasonCode === 'scanning'
      ? '#fbbf24'
      : '#f87171';

  const modeLabel =
    screenMode === 'title'
      ? textEffect === 'scroll'
        ? '歌名滚动'
        : '歌名居中'
      : screenMode === 'lyrics'
        ? playback === 'Paused'
          ? '歌词 · 已暂停'
          : '歌词同步'
        : screenMode === 'clock'
          ? `时钟 · 样式 ${clockStyle}`
          : screenMode === 'spectrum'
            ? '频谱模式'
            : '待机时钟';

  const [ar, ag, ab] = parseHexRgb(ambientColor);

  return (
    <div
      className="relative rounded-2xl p-3.5 transition-shadow duration-500"
      style={{
        backgroundColor: 'var(--bezel-bg)',
        border: `1px solid rgba(${ar}, ${ag}, ${ab}, 0.35)`,
        boxShadow: `inset 0 2px 10px rgba(0,0,0,0.7), 0 0 24px -8px rgba(${ar}, ${ag}, ${ab}, 0.45)`,
      }}
    >
      {/* Subtle hardware bezel telemetry strip */}
      <div className="mb-2 flex items-center justify-between px-1 text-[11px] text-neutral-400">
        <div className="flex items-center gap-2">
          <span
            className="inline-block h-2 w-2 rounded-full"
            style={{
              backgroundColor: statusColor,
              boxShadow: `0 0 8px ${statusColor}`,
            }}
          />
          <span className="font-medium text-neutral-200">Halo PixelBar</span>
          <span className="text-neutral-600">/</span>
          <span className="text-neutral-400">{device.status}</span>
        </div>
        <div className="flex items-center gap-3 font-mono-num text-[11px] text-neutral-500">
          <span className="flex items-center gap-1.5">
            <span
              className="inline-block h-1.5 w-1.5 rounded-full"
              style={{ backgroundColor: ambientColor }}
            />
            <span>{LIGHT_MODE_NAMES[ambientMode] ?? '纯色常亮'}</span>
          </span>
          <span>{modeLabel}</span>
          {device.successfulWrites > 0 && <span>TX {device.successfulWrites}</span>}
        </div>
      </div>

      {/* 1:1 LED dot-matrix canvas */}
      <div className="relative h-[108px] w-full overflow-hidden rounded-xl border border-white/[0.06] bg-[#07080a]">
        <canvas ref={canvasRef} className="h-full w-full block" />
      </div>

      {/* Bottom ambient RGB light bar indicator mirroring physical Halo light strip */}
      <div
        className="mt-2.5 h-[3px] w-full rounded-full opacity-85 transition-colors duration-500"
        style={{
          background:
            ambientMode === 2 || ambientMode === 4 || ambientMode === 5
              ? `linear-gradient(90deg, transparent, ${ambientColor}, #ffffff99, ${ambientColor}, transparent)`
              : `linear-gradient(90deg, rgba(${ar},${ag},${ab},0.15), ${ambientColor}, rgba(${ar},${ag},${ab},0.15))`,
        }}
      />
    </div>
  );
}
