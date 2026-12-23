import { describedBy, FieldNotes, type FieldProps } from './Field.tsx';

interface RadioGroupProps extends FieldProps {
  options: readonly { code: string; label: string }[];
  defaultValue?: string | undefined;
}

export function RadioGroup({ options, defaultValue, ...field }: RadioGroupProps) {
  return (
    <fieldset role="radiogroup" className="space-y-1" {...describedBy(field)}>
      <legend className="font-semibold">{field.label}</legend>
      <FieldNotes {...field} />
      <div className="flex flex-wrap gap-x-6">
        {options.map(({ code, label }, index) => (
          <label key={code} className="inline-flex min-h-11 items-center gap-2">
            <input
              // The first one has the field's id: a link to the field leads to it.
              id={index === 0 ? field.name : undefined}
              type="radio"
              name={field.name}
              value={code}
              defaultChecked={code === defaultValue}
              autoComplete="off"
              className="size-5 accent-accent"
            />
            {label}
          </label>
        ))}
      </div>
    </fieldset>
  );
}
