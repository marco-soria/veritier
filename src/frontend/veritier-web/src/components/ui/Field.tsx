import type { ReactNode } from 'react';

export interface FieldProps {
  /** Also the id of the control, so that a link can lead to it. */
  name: string;
  label: string;
  hint?: string | undefined;
  error?: string | undefined;
}

export const controlClass =
  'block min-h-11 w-full rounded-md border border-control bg-page px-3 py-2 text-ink aria-invalid:border-2 aria-invalid:border-danger';

/** What ties a control to its hint and its error. */
export const describedBy = ({ name, hint, error }: FieldProps) => ({
  'aria-invalid': error ? true : undefined,
  'aria-describedby': [hint && `${name}-hint`, error && `${name}-error`].filter(Boolean).join(' ') || undefined,
});

export function FieldNotes({ name, hint, error }: FieldProps) {
  return (
    <>
      {hint && (
        <p id={`${name}-hint`} className="text-ink-muted">
          {hint}
        </p>
      )}
      {error && (
        <p id={`${name}-error`} className="font-semibold text-danger">
          {error}
        </p>
      )}
    </>
  );
}

export function LabelledField({ children, ...field }: FieldProps & { children: ReactNode }) {
  return (
    <div className="space-y-1">
      <label htmlFor={field.name} className="block font-semibold">
        {field.label}
      </label>
      <FieldNotes {...field} />
      {children}
    </div>
  );
}
