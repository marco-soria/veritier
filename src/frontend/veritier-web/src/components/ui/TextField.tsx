import { controlClass, describedBy, LabelledField, type FieldProps } from './Field.tsx';

interface TextFieldProps extends FieldProps {
  type?: 'text' | 'date';
  defaultValue?: string | undefined;
}

/** For personal data: the browser neither suggests old values nor sends the text to a spelling service. */
export function TextField({ type = 'text', defaultValue, ...field }: TextFieldProps) {
  return (
    <LabelledField {...field}>
      <input
        id={field.name}
        name={field.name}
        type={type}
        defaultValue={defaultValue}
        autoComplete="off"
        spellCheck={false}
        className={controlClass}
        {...describedBy(field)}
      />
    </LabelledField>
  );
}
