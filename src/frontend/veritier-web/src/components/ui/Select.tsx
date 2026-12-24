import { controlClass, describedBy, LabelledField, type FieldProps } from './Field.tsx';

interface SelectProps extends FieldProps {
  options: readonly { code: string; label: string }[];
  defaultValue?: string | undefined;
  /** What no choice means. Null when there is always a choice. */
  emptyLabel?: string | null;
}

export function Select({ options, defaultValue = '', emptyLabel = 'Choose…', ...field }: SelectProps) {
  return (
    <LabelledField {...field}>
      <select
        id={field.name}
        name={field.name}
        defaultValue={defaultValue}
        autoComplete="off"
        className={controlClass}
        {...describedBy(field)}
      >
        {emptyLabel !== null && <option value="">{emptyLabel}</option>}
        {options.map(({ code, label }) => (
          <option key={code} value={code}>
            {label}
          </option>
        ))}
      </select>
    </LabelledField>
  );
}
