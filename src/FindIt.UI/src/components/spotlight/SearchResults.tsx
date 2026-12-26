import { useMemo } from 'react';
import { SearchCategory } from './SearchCategory';
import { type SearchResultItemData } from './SearchResultItem';

function categoryLabel(category: string, isDirectory: boolean): string {
  if (isDirectory) return 'Folders';
  switch (category) {
    case 'document':
      return 'Documents';
    case 'code':
      return 'Code';
    case 'text':
      return 'Text';
    case 'image':
      return 'Images';
    default:
      return 'Files';
  }
}

export function SearchResults({
  results,
  selectedFileId,
  isSearching,
  query,
  onSelectFileId,
  onOpenItem,
  onToggleFavorite
}: {
  results: SearchResultItemData[];
  selectedFileId: number | null;
  isSearching: boolean;
  query: string;
  onSelectFileId: (fileId: number) => void;
  onOpenItem: (item: SearchResultItemData) => void;
  onToggleFavorite: (item: SearchResultItemData) => void;
}) {
  const groups = useMemo(() => {
    if (results.length === 0) return [];
    const topHit = results[0];
    const buckets = new Map<string, SearchResultItemData[]>();
    buckets.set('Top Hit', [topHit]);

    for (let i = 1; i < results.length; i++) {
      const r = results[i];
      const lbl = categoryLabel(r.category, r.isDirectory);
      const list = buckets.get(lbl) ?? [];
      list.push(r);
      buckets.set(lbl, list);
    }
    return Array.from(buckets.entries());
  }, [results]);

  if (results.length === 0) {
    return (
      <div className="py-10 px-4 text-center text-[13px] text-[var(--text-secondary)]">
        {isSearching ? 'Searching...' : `No indexed results for "${query}".`}
      </div>
    );
  }

  return (
    <div className="p-2 space-y-1">
      {groups.map(([label, items]) => (
        <SearchCategory
          key={label}
          label={label}
          items={items}
          selectedFileId={selectedFileId}
          onSelectItem={onSelectFileId}
          onOpenItem={onOpenItem}
          onToggleFavorite={onToggleFavorite}
        />
      ))}
    </div>
  );
}
