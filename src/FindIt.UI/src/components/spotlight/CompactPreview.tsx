import { Maximize2 } from 'lucide-react';
import { PreviewActions } from './PreviewActions';
import { type SearchResultItemData } from './SearchResultItem';

export interface PreviewData {
  fileId: number;
  fileName: string;
  displayPath: string;
  category: string;
  extension: string;
  sizeBytes: number;
  modifiedUtc: number;
  contentStatus: string;
  isFavorite: boolean;
  previewKind: 'text' | 'image' | 'unsupported' | 'error';
  text: string;
  truncated: boolean;
  matches: { start: number; length: number }[];
  fallbackReason: string | null;
}

export function CompactPreview({
  item,
  preview,
  onExpand,
  onOpen,
  onOpenFolder,
  onCopyPath,
  onToggleFavorite
}: {
  item: SearchResultItemData;
  preview: PreviewData | null;
  onExpand: () => void;
  onOpen: () => void;
  onOpenFolder: () => void;
  onCopyPath: () => void;
  onToggleFavorite: () => void;
}) {
  return (
    <div className="w-[290px] shrink-0 flex flex-col bg-[var(--bg-glass-pane)] border-l border-[var(--border-subtle)] overflow-hidden">
      <div className="px-3.5 py-2.5 border-b border-[var(--border-subtle)] flex items-center justify-between gap-2">
        <span className="text-[12.5px] font-medium truncate" title={item.displayPath}>
          {item.fileName}
        </span>
        <button
          type="button"
          onClick={onExpand}
          title="Expand Preview (Ctrl+Shift+P)"
          aria-label="Expand Preview"
          className="p-1 rounded hover:bg-[var(--state-hover)] text-[var(--text-secondary)] shrink-0"
        >
          <Maximize2 className="w-3.5 h-3.5" />
        </button>
      </div>

      <div className="flex-1 overflow-y-auto p-3.5 text-[12px] leading-relaxed text-[var(--text-secondary)] select-text">
        {!preview ? (
          <div>Loading...</div>
        ) : preview.previewKind === 'text' ? (
          <pre className="whitespace-pre-wrap break-words font-sans text-[12px] text-[var(--text-primary)]">
            {preview.text}
          </pre>
        ) : (
          <div className="space-y-1.5">
            <div className="text-[var(--text-primary)] font-medium">{item.isDirectory ? 'Folder' : item.extension.toUpperCase()}</div>
            <div className="text-[11.5px]">{preview.fallbackReason ?? 'Metadata preview only.'}</div>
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
