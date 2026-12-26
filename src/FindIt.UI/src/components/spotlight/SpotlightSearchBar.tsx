import { type RefObject } from 'react';
import * as Popover from '@radix-ui/react-popover';
import { Filter, Search, Settings2, SlidersHorizontal, X } from 'lucide-react';

export function SpotlightSearchBar({
  inputRef,
  query,
  onQueryChange,
  onKeyDown,
  filterOpen,
  onFilterOpenChange,
  onAppendFilter,
  onToggleSettings
}: {
  inputRef: RefObject<HTMLInputElement | null>;
  query: string;
  onQueryChange: (val: string) => void;
  onKeyDown: (e: React.KeyboardEvent<HTMLInputElement>) => void;
  filterOpen: boolean;
  onFilterOpenChange: (open: boolean) => void;
  onAppendFilter: (token: string) => void;
  onToggleSettings: () => void;
}) {
  return (
    <div className="h-[58px] px-4 flex items-center gap-3">
      <Search className="w-5 h-5 text-[var(--text-secondary)] shrink-0" strokeWidth={1.8} />
      <input
        ref={inputRef}
        type="text"
        value={query}
        onChange={(e) => onQueryChange(e.target.value)}
        onKeyDown={onKeyDown}
        placeholder="Search anything..."
        aria-label="FindIt Spotlight Search"
        autoFocus
        className="flex-1 bg-transparent text-[22px] leading-[1.25] font-normal tracking-[-0.01em] text-[var(--text-primary)] placeholder:text-[var(--text-tertiary)] outline-none"
      />

      {query && (
        <button
          type="button"
          onClick={() => {
            onQueryChange('');
            inputRef.current?.focus();
          }}
          aria-label="Clear search"
          className="p-1 rounded-full text-[var(--text-secondary)] hover:text-[var(--text-primary)] hover:bg-[var(--state-hover)] transition-colors"
        >
          <X className="w-4 h-4" />
        </button>
      )}

      <Popover.Root open={filterOpen} onOpenChange={onFilterOpenChange}>
        <Popover.Trigger asChild>
          <button
            type="button"
            title="Filters"
            aria-label="Search Filters"
            className="p-1.5 rounded-lg text-[var(--text-tertiary)] hover:text-[var(--text-primary)] hover:bg-[var(--state-hover)] transition-colors"
          >
            <SlidersHorizontal className="w-4 h-4" />
          </button>
        </Popover.Trigger>
        <Popover.Portal>
          <Popover.Content
            sideOffset={8}
            align="end"
            className="w-60 p-2.5 rounded-xl bg-[var(--bg-surface)]/95 border border-[var(--border-glass)] shadow-2xl text-[var(--text-primary)] space-y-2 z-50"
          >
            <div className="text-[11px] font-medium uppercase tracking-wider text-[var(--text-tertiary)] flex items-center gap-1.5 px-1">
              <Filter className="w-3 h-3" />
              Filters
            </div>
            <div className="flex flex-wrap gap-1.5">
              {[
                { label: 'PDF', token: 'type:pdf' },
                { label: 'Documents', token: 'type:doc' },
                { label: 'Code', token: 'type:code' },
                { label: 'Folders', token: 'type:folder' },
                { label: 'Images', token: 'type:image' },
                { label: 'Last 7d', token: 'modified:7d' },
                { label: 'Favorites', token: 'is:favorite' }
              ].map((f) => (
                <button
                  key={f.token}
                  type="button"
                  onClick={() => onAppendFilter(f.token)}
                  className="px-2 py-1 rounded-md text-[11.5px] bg-[var(--bg-elevated)] hover:bg-[var(--accent-subtle)] hover:text-[var(--accent-primary)] transition-colors"
                >
                  {f.label}
                </button>
              ))}
            </div>
          </Popover.Content>
        </Popover.Portal>
      </Popover.Root>

      <button
        type="button"
        onClick={onToggleSettings}
        title="Settings & Library"
        aria-label="Settings and Library"
        className="p-1.5 rounded-lg text-[var(--text-tertiary)] hover:text-[var(--text-primary)] hover:bg-[var(--state-hover)] transition-colors"
      >
        <Settings2 className="w-4 h-4" />
      </button>
    </div>
  );
}
