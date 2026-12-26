import { useMemo } from 'react';
import { ChevronDown, ChevronUp, Minimize2 } from 'lucide-react';
import { PreviewActions } from './PreviewActions';
import { type PreviewData } from './CompactPreview';
import { type SearchResultItemData } from './SearchResultItem';

export function ExpandedPreview({
  item,
  preview,
  activeMatchIndex,
  onPrevMatch,
  onNextMatch,
  onCollapse,
  onOpen,
  onOpenFolder,
  onCopyPath,
  onToggleFavorite
}: {
  item: SearchResultItemData;
  preview: PreviewData | null;
  activeMatchIndex: number;
  onPrevMatch: () => void;
  onNextMatch: () => void;
  onCollapse: () => void;
  onOpen: () => void;
  onOpenFolder: () => void;
  onCopyPath: () => void;
  onToggleFavorite: () => void;
}) {
  const slices = useMemo(() => {
    if (!preview || preview.previewKind !== 'text') return null;
    if (preview.matches.length === 0) return [{ text: preview.text, isMatch: false, isActive: false }];

    const out: { text: string; isMatch: boolean; isActive: boolean }[] = [];
    let cursor = 0;
    preview.matches.forEach((m, idx) => {
      if (m.start < cursor) return;
      if (m.start > cursor) out.push({ text: preview.text.slice(cursor, m.start), isMatch: false, isActive: false });
      out.push({
        text: preview.text.slice(m.start, m.start + m.length),
        isMatch: true,
        isActive: idx === activeMatchIndex
      });
      cursor = m.start + m.length;
    });
    if (cursor < preview.text.length) {
      out.push({ text: preview.text.slice(cursor), isMatch: false, isActive: false });
    }
    return out;
  }, [preview, activeMatchIndex]);

  return (
    <div className="w-[440px] shrink-0 flex flex-col bg-[var(--bg-glass-pane)] border-l border-[var(--border-subtle)] overflow-hidden">
      <div className="px-3.5 py-2.5 border-b border-[var(--border-subtle)] flex items-center justify-between gap-2">
        <div className="min-w-0">
          <div className="text-[12.5px] font-medium truncate">{item.fileName}</div>
          <div className="text-[11px] text-[var(--text-tertiary)] truncate">{item.parentPath}</div>
        </div>
        <button
          type="button"
          onClick={onCollapse}
          title="Compact Preview"
          aria-label="Collapse Preview"
          className="p-1 rounded hover:bg-[var(--state-hover)] text-[var(--text-secondary)] shrink-0"
        >
          <Minimize2 className="w-3.5 h-3.5" />
        </button>
      </div>

      {preview && preview.matches.length > 0 && (
        <div className="px-3.5 py-1.5 border-b border-[var(--border-subtle)] flex items-center justify-between text-[11.5px] text-[var(--text-secondary)]">
          <span>
            Match {activeMatchIndex + 1} of {preview.matches.length}
          </span>
          <div className="flex gap-1">
            <button type="button" onClick={onPrevMatch} className="p-0.5 rounded hover:bg-[var(--state-hover)]">
              <ChevronUp className="w-3.5 h-3.5" />
            </button>
            <button type="button" onClick={onNextMatch} className="p-0.5 rounded hover:bg-[var(--state-hover)]">
              <ChevronDown className="w-3.5 h-3.5" />
            </button>
          </div>
        </div>
      )}

      <div className="flex-1 overflow-y-auto p-3.5 text-[12.5px] leading-relaxed text-[var(--text-secondary)] select-text">
        {!preview ? (
          <div>Loading preview...</div>
        ) : preview.previewKind === 'text' && slices ? (
          <pre className="whitespace-pre-wrap break-words font-sans text-[12.5px] text-[var(--text-primary)]">
            {slices.map((s, idx) =>
              s.isMatch ? (
                <mark
                  key={idx}
                  className={`rounded-[3px] px-0.5 ${
                    s.isActive ? 'bg-[var(--accent-primary)] text-white' : 'bg-[var(--accent-subtle)] text-[var(--text-primary)]'
                  }`}
                >
                  {s.text}
                </mark>
              ) : (
                <span key={idx}>{s.text}</span>
              )
            )}
          </pre>
        ) : (
          <div className="space-y-2">
            <div className="text-[var(--text-primary)] font-medium">Preview unavailable</div>
            <div>{preview.fallbackReason ?? 'Unsupported format.'}</div>
          </div>
        )}
        {preview?.truncated && (
          <div className="mt-2 text-[11px] text-[var(--text-tertiary)]">
            Preview truncated. Open original to read the full document.
          </div>
        )}
      </div>

      <PreviewActions
        item={item}
        onOpen={onOpen}
        onOpenFolder={onOpenFolder}
        onCopyPath={onCopyPath}
        onToggleFavorite={onToggleFavorite}
      />
    </div>
  );
}
