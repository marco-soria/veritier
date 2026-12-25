import type { ComponentProps } from 'react';

const base = 'inline-flex min-h-11 items-center justify-center rounded-md border px-5 py-2 no-underline';
const variants = {
  primary: `${base} border-accent bg-accent text-on-accent hover:bg-accent-hover hover:text-on-accent`,
  secondary: `${base} border-accent text-accent hover:border-accent-hover hover:text-accent-hover`,
  /** For what ends or erases something. Its words say it too, never the colour alone. */
  danger: `${base} border-danger bg-danger text-on-accent hover:text-on-accent hover:underline`,
};

/** For a link that looks like a button. */
export const buttonClass = (variant: keyof typeof variants = 'primary') => variants[variant];

interface ButtonProps extends Omit<ComponentProps<'button'>, 'className'> {
  variant?: keyof typeof variants;
}

export function Button({ variant, type = 'button', ...props }: ButtonProps) {
  return <button type={type} className={buttonClass(variant)} {...props} />;
}
