import { Copy, ExternalLink, FolderOpen, Star } from 'lucide-react';
import { type SearchResultItemData } from './SearchResultItem';

function formatBytes(bytes: number): string {
  if (bytes <= 0) return '0 B';
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

export function PreviewActions({
  item,
  onOpen,
  onOpenFolder,
  onCopyPath,
  onToggleFavorite
}: {
  item: SearchResultItemData;
  onOpen: () => void;
  onOpenFolder: () => void;
  onCopyPath: () => void;
  onToggleFavorite: () => void;
}) {
  return (
    <div className="px-3.5 py-2.5 border-t border-[var(--border-subtle)] space-y-2">
      <div className="text-[11px] text-[var(--text-tertiary)] flex justify-between">
        <span>{item.isDirectory ? 'Folder' : formatBytes(item.sizeBytes)}</span>
        <span className="truncate ml-2">{item.matchExplanation}</span>
      </div>
      <div className="flex items-center gap-1.5">
        <button
          type="button"
          onClick={onOpen}
          className="flex-1 px-2.5 py-1.5 rounded-lg bg-[var(--accent-primary)] text-white text-[12px] font-medium flex items-center justify-center gap-1.5 hover:opacity-90 transition-opacity"
        >
          <ExternalLink className="w-3.5 h-3.5" />
          Open
        </button>
        <button
          type="button"
          title="Open Folder (Shift+Enter)"
          onClick={onOpenFolder}
          className="p-1.5 rounded-lg border border-[var(--border-subtle)] hover:bg-[var(--state-hover)] text-[var(--text-secondary)]"
        >
          <FolderOpen className="w-3.5 h-3.5" />
        </button>
        <button
          type="button"
          title="Copy Path (Ctrl+Shift+C)"
          onClick={onCopyPath}
          className="p-1.5 rounded-lg border border-[var(--border-subtle)] hover:bg-[var(--state-hover)] text-[var(--text-secondary)]"
        >
          <Copy className="w-3.5 h-3.5" />
        </button>
        <button
          type="button"
          title={item.isFavorite ? 'Remove Favorite' : 'Add Favorite'}
          onClick={onToggleFavorite}
          className="p-1.5 rounded-lg border border-[var(--border-subtle)] hover:bg-[var(--state-hover)] text-[var(--text-secondary)]"
        >
          <Star className={`w-3.5 h-3.5 ${item.isFavorite ? 'fill-[#e5a54b] text-[#e5a54b]' : ''}`} />
        </button>
      </div>
    </div>
  );
}
