import { motion } from 'motion/react';
import {
  FileCode2,
  FileSpreadsheet,
  FileText,
  Folder,
  Image as ImageIcon,
  Presentation,
  Star
} from 'lucide-react';

export interface SnippetSegment {
  text: string;
  isMatch: boolean;
}

export interface SearchResultItemData {
  fileId: number;
  fileName: string;
  displayPath: string;
  parentPath: string;
  extension: string;
  category: string;
  isDirectory: boolean;
  sizeBytes: number;
  modifiedUtc: number;
  contentStatus: string;
  isFavorite: boolean;
  matchTier: number;
  score: number;
  matchExplanation: string;
  nameHighlights: SnippetSegment[];
  contentSnippet: SnippetSegment[];
}

export function HighlightedSegments({ segments }: { segments: SnippetSegment[] }) {
  return (
    <>
      {segments.map((seg, i) =>
        seg.isMatch ? (
          <mark
            key={i}
            className="bg-[var(--accent-subtle)] text-[var(--text-primary)] rounded-[3px] px-0.5 font-semibold"
          >
            {seg.text}
          </mark>
        ) : (
          <span key={i}>{seg.text}</span>
        )
      )}
    </>
  );
}

function ItemIcon({ category, extension, isDirectory }: { category: string; extension: string; isDirectory: boolean }) {
  const cls = 'w-[18px] h-[18px] shrink-0';
  if (isDirectory) return <Folder className={`${cls} text-[#e5a54b]`} />;
  if (extension === 'pptx' || extension === 'ppt') return <Presentation className={`${cls} text-[#e5a54b]`} />;
  if (extension === 'xlsx' || extension === 'xls') return <FileSpreadsheet className={`${cls} text-[#35b77a]`} />;
  if (category === 'code') return <FileCode2 className={`${cls} text-[#35b77a]`} />;
  if (category === 'image') return <ImageIcon className={`${cls} text-[#a78bfa]`} />;
  return <FileText className={`${cls} text-[var(--accent-primary)]`} />;
}

export function SearchResultItem({
  item,
  selected,
  onSelect,
  onOpen,
  onToggleFavorite
}: {
  item: SearchResultItemData;
  selected: boolean;
  onSelect: () => void;
  onOpen: () => void;
  onToggleFavorite: () => void;
}) {
  return (
    <li
      role="option"
      aria-selected={selected}
      onMouseEnter={onSelect}
      onClick={onSelect}
      onDoubleClick={onOpen}
      className="relative px-2.5 py-1.5 rounded-[9px] flex items-center gap-2.5 cursor-pointer select-none"
    >
      {selected && (
        <motion.div
          layoutId="spotlight-active-row"
          transition={{ duration: 0.12, ease: [0.2, 0, 0, 1] }}
          className="absolute inset-0 rounded-[9px] bg-[var(--selection-bg)]"
        />
      )}
      <div className="relative z-10 flex items-center gap-2.5 w-full min-w-0">
        <ItemIcon category={item.category} extension={item.extension} isDirectory={item.isDirectory} />
        <div className="min-w-0 flex-1">
          <div className="flex items-center justify-between gap-2">
            <span className="text-[13.5px] font-medium truncate">
              <HighlightedSegments segments={item.nameHighlights} />
            </span>
            <div className="flex items-center gap-1.5 shrink-0">
              {item.isFavorite && <Star className="w-3 h-3 fill-[#e5a54b] text-[#e5a54b]" />}
              <span className="text-[11px] text-[var(--text-tertiary)]">
                {item.isDirectory ? 'Folder' : item.extension.toUpperCase() || item.category}
              </span>
            </div>
          </div>
          <div className="text-[11.5px] text-[var(--text-secondary)] truncate">
            {item.contentSnippet.length > 0 ? (
              <HighlightedSegments segments={item.contentSnippet} />
            ) : (
              <span>{item.parentPath}</span>
            )}
          </div>
        </div>
        {!item.isFavorite && selected && (
          <button
            type="button"
            onClick={(e) => {
              e.stopPropagation();
              onToggleFavorite();
            }}
            aria-label="Add to favorites"
            className="p-1 rounded hover:bg-[var(--state-hover)] text-[var(--text-tertiary)]"
          >
            <Star className="w-3.5 h-3.5" />
          </button>
        )}
      </div>
    </li>
  );
}
