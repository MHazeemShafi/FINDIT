import { type ReactNode, type RefObject } from 'react';
import { MotionConfig, motion } from 'motion/react';

export function SpotlightWindow({
  containerRef,
  reducedMotion,
  children
}: {
  containerRef: RefObject<HTMLDivElement | null>;
  reducedMotion: boolean;
  children: ReactNode;
}) {
  return (
    <MotionConfig reducedMotion={reducedMotion ? 'always' : 'user'}>
      <div className="w-full h-full flex items-start justify-center bg-transparent">
        <motion.div
          ref={containerRef}
          initial={{ opacity: 0, scale: 0.985 }}
          animate={{ opacity: 1, scale: 1 }}
          exit={{ opacity: 0, scale: 0.985 }}
          transition={{ duration: 0.14, ease: [0.2, 0, 0, 1] }}
          className="w-full rounded-[18px] border border-[var(--border-glass)] bg-[var(--bg-glass)] text-[var(--text-primary)] overflow-hidden"
        >
          {children}
        </motion.div>
      </div>
    </MotionConfig>
  );
}
