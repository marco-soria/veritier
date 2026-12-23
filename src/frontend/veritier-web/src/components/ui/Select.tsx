import { controlClass, describedBy, LabelledField, type FieldProps } from './Field.tsx';

interface SelectProps extends FieldProps {
  options: readonly { code: string; label: string }[];
  defaultValue?: string | undefined;
}

export function Select({ options, defaultValue = '', ...field }: SelectProps) {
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
        <option value="">Choose…</option>
        {options.map(({ code, label }) => (
          <option key={code} value={code}>
            {label}
          </option>
        ))}
      </select>
    </LabelledField>
  );
}
