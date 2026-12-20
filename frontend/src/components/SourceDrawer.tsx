import { useEffect, useState } from 'react';
import { Check, Loader2, Play, Search, Trash2, X } from 'lucide-react';
import { bridge } from '../bridge';
import type { AppState, MusicPlayer, SourceCandidate } from '../types';

interface Props {
  open: boolean;
  state: AppState;
  onClose: () => void;
  onToast: (msg: string) => void;
}

function fmtDur(sec: number): string {
  if (!Number.isFinite(sec) || sec <= 0) return '—';
  const m = Math.floor(sec / 60);
  const s = Math.round(sec % 60);
  return `${m}:${String(s).padStart(2, '0')}`;
}

export function SourceDrawer({ open, state, onClose, onToast }: Props) {
  const [platform, setPlatform] = useState<MusicPlayer>(state.source ?? 'QQMusic');
  const [query, setQuery] = useState('');
  const [loading, setLoading] = useState(false);
  const [applyingId, setApplyingId] = useState<string | null>(null);
  const [candidates, setCandidates] = useState<SourceCandidate[]>([]);
  const [selected, setSelected] = useState<SourceCandidate | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (!open) return;
    const defaultPlatform = state.source ?? 'QQMusic';
    setPlatform(defaultPlatform);
    const defaultQuery = [state.title, state.artist].filter(Boolean).join(' ').trim();
    setQuery(defaultQuery);
    setCandidates([]);
    setSelected(null);
    setError(null);
    if (defaultQuery) {
      void runSearch(defaultPlatform, defaultQuery);
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open, state.song?.id]);

  if (!open) return null;

  async function runSearch(targetPlatform: MusicPlayer, q: string) {
    if (!q.trim()) return;
    setLoading(true);
    setError(null);
    try {
      const res = await bridge.invoke<{ candidates: SourceCandidate[] }>('searchSources', {
        platform: targetPlatform,
        query: q.trim(),
        song: state.song ?? undefined,
      });
      setCandidates(res.candidates ?? []);
      const firstAccepted = (res.candidates ?? []).find((c) => c.accepted) ?? null;
      setSelected(firstAccepted);
    } catch (e: any) {
      setError(e?.message || '搜索失败，请稍后重试');
    } finally {
      setLoading(false);
    }
  }

  async function handleTrial(cand: SourceCandidate) {
    setApplyingId(cand.songId);
    setError(null);
    try {
      await bridge.invoke('trialSource', { platform: cand.platform, songId: cand.songId });
      setSelected(cand);
      onToast('已推送试用歌词到像素屏，请确认节奏是否对齐');
    } catch (e: any) {
      setError(e?.message || '试用失败');
    } finally {
      setApplyingId(null);
    }
  }

  async function handleConfirm(cand: SourceCandidate) {
    setApplyingId(cand.songId);
    setError(null);
    try {
      await bridge.invoke('confirmSource', { platform: cand.platform, songId: cand.songId });
      onToast('已记住该曲目的歌词来源');
      onClose();
    } catch (e: any) {
      setError(e?.message || '保存来源失败');
    } finally {
      setApplyingId(null);
    }
  }

  async function handleForget() {
    try {
      await bridge.invoke('forgetSource', {});
      onToast('已清除当前曲目绑定，将重新自动匹配');
      onClose();
    } catch (e: any) {
      setError(e?.message || '操作失败');
    }
  }

  return (
    <div className="fixed inset-0 z-50 flex justify-end bg-black/45 backdrop-blur-[2px]" onClick={onClose}>
      <div
        className="flex h-full w-[480px] max-w-[92vw] flex-col shadow-2xl"
        style={{
          backgroundColor: 'var(--bg-chassis)',
          borderLeft: '1px solid var(--border-strong)',
        }}
        onClick={(e) => e.stopPropagation()}
      >
        {/* Header */}
        <div
          className="flex items-start justify-between gap-3 px-5 py-4"
          style={{ borderBottom: '1px solid var(--border-hairline)' }}
        >
          <div className="min-w-0">
            <h2 className="text-base font-semibold">选择歌词来源</h2>
            <p className="mt-0.5 truncate text-xs" style={{ color: 'var(--ink-secondary)' }}>
              {state.title ? `${state.title} · ${state.artist ?? ''}` : '搜索关键词或粘贴 QQ / 网易云歌曲链接'}
            </p>
          </div>
          <button
            onClick={onClose}
            aria-label="关闭来源选择抽屉"
            title="关闭"
            className="rounded-lg p-1.5 transition-colors hover:opacity-75 cursor-pointer"
            style={{ color: 'var(--ink-secondary)' }}
          >
            <X className="h-4 w-4" />
          </button>
        </div>

        {/* Search Controls */}
        <div className="space-y-3 px-5 py-4" style={{ borderBottom: '1px solid var(--border-hairline)' }}>
          <div className="flex items-center gap-2">
            {(['QQMusic', 'NetEaseMusic'] as MusicPlayer[]).map((p) => {
              const active = platform === p;
              return (
                <button
                  key={p}
                  onClick={() => {
                    setPlatform(p);
                    if (query.trim()) void runSearch(p, query);
                  }}
                  className="rounded-lg px-3 py-1.5 text-xs font-medium transition-colors cursor-pointer"
                  style={{
                    backgroundColor: active ? 'var(--accent)' : 'var(--bg-surface)',
                    color: active ? 'var(--accent-ink)' : 'var(--ink-secondary)',
                    border: active ? 'none' : '1px solid var(--border-hairline)',
                  }}
                >
                  {p === 'QQMusic' ? 'QQ 音乐' : '网易云音乐'}
                </button>
              );
            })}
          </div>

          <form
            className="flex gap-2"
            onSubmit={(e) => {
              e.preventDefault();
              void runSearch(platform, query);
            }}
          >
            <input
              type="text"
              value={query}
              onChange={(e) => setQuery(e.target.value)}
              placeholder="输入歌名、歌手，或粘贴歌曲链接"
              className="flex-1 rounded-xl px-3 py-2 text-xs outline-none"
              style={{
                backgroundColor: 'var(--bg-surface)',
                border: '1px solid var(--border-strong)',
                color: 'var(--ink-primary)',
              }}
            />
            <button
              type="submit"
              disabled={loading}
              className="flex items-center gap-1.5 rounded-xl px-3.5 py-2 text-xs font-medium cursor-pointer disabled:opacity-50"
              style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border-strong)' }}
            >
              {loading ? <Loader2 className="h-3.5 w-3.5 animate-spin" /> : <Search className="h-3.5 w-3.5" />}
              <span>搜索</span>
            </button>
          </form>

          {error && (
            <p className="text-xs" style={{ color: 'var(--danger)' }}>
              {error}
            </p>
          )}
        </div>

        {/* Candidate List */}
        <div className="min-h-0 flex-1 overflow-y-auto px-5 py-3 space-y-2">
          {loading ? (
            <div className="flex h-40 items-center justify-center gap-2 text-xs" style={{ color: 'var(--ink-secondary)' }}>
              <Loader2 className="h-4 w-4 animate-spin" />
              <span>正在检索并核验时长与版本…</span>
            </div>
          ) : candidates.length === 0 ? (
            <div className="flex h-40 items-center justify-center text-xs" style={{ color: 'var(--ink-muted)' }}>
              暂无候选结果，可尝试简化关键词或切换另一平台
            </div>
          ) : (
            candidates.map((cand) => {
              const isSel = selected?.songId === cand.songId;
              return (
                <div
                  key={`${cand.platform}-${cand.songId}`}
                  onClick={() => cand.accepted && setSelected(cand)}
                  className="rounded-xl p-3 transition-colors"
                  style={{
                    backgroundColor: isSel ? 'var(--accent-soft)' : 'var(--bg-surface)',
                    border: isSel ? '1px solid var(--accent)' : '1px solid var(--border-hairline)',
                    opacity: cand.accepted ? 1 : 0.55,
                    cursor: cand.accepted ? 'pointer' : 'not-allowed',
                  }}
                >
                  <div className="flex items-start justify-between gap-2">
                    <div className="min-w-0">
                      <p className="truncate text-sm font-medium">{cand.title}</p>
                      <p className="mt-0.5 truncate text-xs" style={{ color: 'var(--ink-secondary)' }}>
                        {[cand.singers, cand.album, fmtDur(cand.durationSec)].filter(Boolean).join(' · ')}
                      </p>
                    </div>
                    <span
                      className="shrink-0 rounded-md px-2 py-0.5 text-[11px] font-medium"
                      style={{
                        backgroundColor: cand.accepted ? 'rgba(16,185,129,0.14)' : 'var(--bg-subtle)',
                        color: cand.accepted ? 'var(--ok)' : 'var(--ink-muted)',
                      }}
                    >
                      {cand.accepted ? '可试用' : '不匹配'}
                    </span>
                  </div>
                  {!cand.accepted && (
                    <p className="mt-1.5 text-[11px]" style={{ color: 'var(--ink-muted)' }}>
                      {cand.reason}
                    </p>
                  )}
                </div>
              );
            })
          )}
        </div>

        {/* Footer Actions */}
        <div
          className="flex items-center justify-between gap-2 px-5 py-3.5"
          style={{ borderTop: '1px solid var(--border-hairline)', backgroundColor: 'var(--bg-surface)' }}
        >
          {state.mapping ? (
            <button
              onClick={handleForget}
              className="flex items-center gap-1.5 rounded-xl px-3 py-2 text-xs font-medium cursor-pointer"
              style={{ color: 'var(--danger)' }}
            >
              <Trash2 className="h-3.5 w-3.5" />
              <span>忘记来源</span>
            </button>
          ) : (
            <div />
          )}

          <div className="flex items-center gap-2">
            <button
              disabled={!selected || applyingId !== null}
              onClick={() => selected && void handleTrial(selected)}
              className="flex items-center gap-1.5 rounded-xl px-3.5 py-2 text-xs font-medium cursor-pointer disabled:opacity-40"
              style={{ backgroundColor: 'var(--bg-subtle)', color: 'var(--ink-primary)' }}
            >
              <Play className="h-3.5 w-3.5" />
              <span>试用歌词</span>
            </button>
            <button
              disabled={!selected || applyingId !== null}
              onClick={() => selected && void handleConfirm(selected)}
              className="flex items-center gap-1.5 rounded-xl px-4 py-2 text-xs font-semibold cursor-pointer disabled:opacity-40"
              style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-ink)' }}
            >
              <Check className="h-3.5 w-3.5" />
              <span>记住此来源</span>
            </button>
          </div>
        </div>
      </div>
    </div>
  );
}
