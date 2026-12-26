import { SearchResultItem, type SearchResultItemData } from './SearchResultItem';

export function SearchCategory({
  label,
  items,
  selectedFileId,
  onSelectItem,
  onOpenItem,
  onToggleFavorite
}: {
  label: string;
  items: SearchResultItemData[];
  selectedFileId: number | null;
  onSelectItem: (fileId: number) => void;
  onOpenItem: (item: SearchResultItemData) => void;
  onToggleFavorite: (item: SearchResultItemData) => void;
}) {
  if (items.length === 0) return null;

  return (
    <div className="space-y-0.5">
      <div className="px-2.5 pt-1.5 pb-0.5 text-[10.5px] font-semibold uppercase tracking-wider text-[var(--text-tertiary)]">
        {label}
      </div>
      <ul role="listbox" aria-label={label} className="space-y-0.5">
        {items.map((item) => (
          <SearchResultItem
            key={item.fileId}
            item={item}
            selected={item.fileId === selectedFileId}
            onSelect={() => onSelectItem(item.fileId)}
            onOpen={() => onOpenItem(item)}
            onToggleFavorite={() => onToggleFavorite(item)}
          />
        ))}
      </ul>
    </div>
  );
}
