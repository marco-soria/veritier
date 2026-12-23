import type { ComponentProps } from 'react';

const tones = {
  info: 'border-accent bg-surface',
  danger: 'border-danger bg-danger-surface [&_a]:text-danger-link [&_a]:hover:text-danger-link',
};

interface MessageProps extends Omit<ComponentProps<'div'>, 'className'> {
  tone?: keyof typeof tones;
}

/** A block that stands out. Give it a role or the focus when it appears after an action. */
export function Message({ tone = 'info', ...props }: MessageProps) {
  return <div className={`space-y-2 border-l-4 px-4 py-3 ${tones[tone]}`} {...props} />;
}
