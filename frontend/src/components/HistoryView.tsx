import { useEffect, useState } from 'react';
import { CheckCircle2, Clock, RefreshCw, Search, Trash2 } from 'lucide-react';
import { bridge } from '../bridge';
import type { HistoryEntry } from '../types';

interface Props {
  onToast: (msg: string) => void;
  onOpenCurrentPicker: () => void;
  canPickCurrent: boolean;
}

export function HistoryView({ onToast, onOpenCurrentPicker, canPickCurrent }: Props) {
  const [entries, setEntries] = useState<HistoryEntry[]>([]);
  const [tab, setTab] = useState<'pending' | 'confirmed'>('confirmed');
  const [search, setSearch] = useState('');
  const [loading, setLoading] = useState(false);

  async function load() {
    setLoading(true);
    try {
      const res = await bridge.invoke<{ entries: HistoryEntry[] }>('getHistory');
      setEntries(res.entries ?? []);
    } finally {
      setLoading(false);
    }
  }

  useEffect(() => {
    void load();
  }, []);

  const filtered = entries.filter((e) => {
    const matchTab = tab === 'confirmed' ? e.confirmed : !e.confirmed;
    if (!matchTab) return false;
    if (!search.trim()) return true;
    const q = search.trim().toLowerCase();
    return (
      e.song.title.toLowerCase().includes(q) ||
      e.song.artist.toLowerCase().includes(q) ||
      e.song.album.toLowerCase().includes(q)
    );
  });

  const pendingCount = entries.filter((e) => !e.confirmed).length;
  const confirmedCount = entries.filter((e) => e.confirmed).length;

  async function handleRemove(entry: HistoryEntry) {
    try {
      const res = await bridge.invoke<{ entries: HistoryEntry[] }>('removeHistory', {
        playback: entry.playback,
        song: entry.song,
      });
      setEntries(res.entries ?? []);
      onToast(`已移除「${entry.song.title}」的来源记录`);
    } catch (e: any) {
      onToast(e?.message || '移除失败');
    }
  }

  async function handleHide(entry: HistoryEntry) {
    try {
      const res = await bridge.invoke<{ entries: HistoryEntry[] }>('hideHistory', {
        keys: [entry.key],
      });
      setEntries(res.entries ?? []);
      onToast(`已忽略「${entry.song.title}」`);
    } catch (e: any) {
      onToast(e?.message || '操作失败');
    }
  }

  return (
    <div className="flex h-full flex-col gap-4">
      {/* Header */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="text-lg font-semibold">歌词源与历史</h1>
          <p className="text-xs" style={{ color: 'var(--ink-secondary)' }}>
            管理已记住的歌曲来源映射与待确认记录（仅保存来源 ID，不存储歌词正文）
          </p>
        </div>
        <div className="flex items-center gap-2">
          {canPickCurrent && (
            <button
              onClick={onOpenCurrentPicker}
              className="flex items-center gap-1.5 rounded-xl px-3.5 py-2 text-xs font-semibold cursor-pointer"
              style={{ backgroundColor: 'var(--accent)', color: 'var(--accent-ink)' }}
            >
              <Search className="h-3.5 w-3.5" />
              <span>为当前曲目换源</span>
            </button>
          )}
          <button
            onClick={() => void load()}
            className="flex items-center gap-1.5 rounded-xl px-3 py-2 text-xs font-medium cursor-pointer"
            style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border-hairline)' }}
          >
            <RefreshCw className={`h-3.5 w-3.5 ${loading ? 'animate-spin' : ''}`} />
            <span>刷新</span>
          </button>
        </div>
      </div>

      {/* Filter Bar */}
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex rounded-xl p-1 text-xs" style={{ backgroundColor: 'var(--bg-subtle)' }}>
          <button
            onClick={() => setTab('confirmed')}
            className="flex items-center gap-1.5 rounded-lg px-3 py-1.5 font-medium cursor-pointer"
            style={{
              backgroundColor: tab === 'confirmed' ? 'var(--bg-surface)' : 'transparent',
              color: tab === 'confirmed' ? 'var(--ink-primary)' : 'var(--ink-secondary)',
            }}
          >
            <CheckCircle2 className="h-3.5 w-3.5" />
            <span>已确认 ({confirmedCount})</span>
          </button>
          <button
            onClick={() => setTab('pending')}
            className="flex items-center gap-1.5 rounded-lg px-3 py-1.5 font-medium cursor-pointer"
            style={{
              backgroundColor: tab === 'pending' ? 'var(--bg-surface)' : 'transparent',
              color: tab === 'pending' ? 'var(--ink-primary)' : 'var(--ink-secondary)',
            }}
          >
            <Clock className="h-3.5 w-3.5" />
            <span>待确认 ({pendingCount})</span>
          </button>
        </div>

        <div className="relative w-64">
          <Search
            className="pointer-events-none absolute left-3 top-1/2 h-3.5 w-3.5 -translate-y-1/2"
            style={{ color: 'var(--ink-muted)' }}
          />
          <input
            type="text"
            value={search}
            onChange={(e) => setSearch(e.target.value)}
            placeholder="筛选歌名、歌手或专辑…"
            className="w-full rounded-xl py-1.5 pl-8 pr-3 text-xs outline-none"
            style={{
              backgroundColor: 'var(--bg-surface)',
              border: '1px solid var(--border-hairline)',
              color: 'var(--ink-primary)',
            }}
          />
        </div>
      </div>

      {/* List */}
      <div
        className="min-h-0 flex-1 overflow-y-auto rounded-2xl p-3 space-y-2"
        style={{ backgroundColor: 'var(--bg-surface)', border: '1px solid var(--border-hairline)' }}
      >
        {filtered.length === 0 ? (
          <div className="flex h-48 items-center justify-center text-xs" style={{ color: 'var(--ink-muted)' }}>
            {tab === 'confirmed' ? '暂无已确认的手动来源映射' : '暂无待确认的曲目'}
          </div>
        ) : (
          filtered.map((entry) => (
            <div
              key={entry.key}
              className="flex items-center justify-between gap-4 rounded-xl px-4 py-3"
              style={{ backgroundColor: 'var(--bg-chassis)', border: '1px solid var(--border-hairline)' }}
            >
              <div className="min-w-0">
                <div className="flex items-center gap-2">
                  <span className="truncate text-sm font-medium">{entry.song.title}</span>
                  <span
                    className="shrink-0 rounded-md px-1.5 py-0.5 text-[10px] font-medium"
                    style={{ backgroundColor: 'var(--bg-subtle)', color: 'var(--ink-secondary)' }}
                  >
                    播放自 {entry.playback === 'NetEaseMusic' ? '网易云' : 'QQ 音乐'}
                  </span>
                  {entry.mapping && (
                    <span
                      className="shrink-0 rounded-md px-1.5 py-0.5 text-[10px] font-medium"
                      style={{ backgroundColor: 'var(--accent-soft)', color: 'var(--accent)' }}
                    >
                      词源 {entry.mapping.platform === 'NetEaseMusic' ? '网易云' : 'QQ 音乐'} · {entry.mapping.songId}
                    </span>
                  )}
                </div>
                <p className="mt-0.5 truncate text-xs" style={{ color: 'var(--ink-secondary)' }}>
                  {[entry.song.artist, entry.song.album, entry.updated].filter(Boolean).join(' · ')}
                </p>
              </div>
              <div className="flex shrink-0 items-center gap-1.5">
                <button
                  onClick={() => (tab === 'confirmed' ? void handleRemove(entry) : void handleHide(entry))}
                  className="flex items-center gap-1 rounded-lg px-2.5 py-1.5 text-xs transition-colors cursor-pointer"
                  style={{ backgroundColor: 'var(--bg-surface)', color: 'var(--ink-secondary)', border: '1px solid var(--border-hairline)' }}
                >
                  <Trash2 className="h-3.5 w-3.5" />
                  <span>{tab === 'confirmed' ? '移除映射' : '忽略'}</span>
                </button>
              </div>
            </div>
          ))
        )}
      </div>
    </div>
  );
}
