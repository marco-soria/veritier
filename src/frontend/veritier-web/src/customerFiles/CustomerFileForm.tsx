import { useEffect, useRef, useState, type ReactNode, type SubmitEvent } from 'react';
import { Link, useNavigate } from 'react-router';
import { messageFor } from '../components/LoadStatus.tsx';
import { MayBeYours } from '../components/MayBeYours.tsx';
import type { ApiFailure, ApiResult, GetAccessToken } from '../api/client.ts';
import type { CustomerFile, CustomerFileInput, SaveFailure } from '../api/customerFiles.ts';
import { useAuthSession } from '../auth/AuthSession.ts';
import { Button } from '../components/ui/Button.tsx';
import { Message } from '../components/ui/Message.tsx';
import { RadioGroup } from '../components/ui/RadioGroup.tsx';
import { Select } from '../components/ui/Select.tsx';
import { TextField } from '../components/ui/TextField.tsx';
import { messageForField, type FieldErrors, type FieldName } from './fieldMessages.ts';
import { countryOptions, optionsFor } from './labels.ts';

export type SaveResult = ApiResult<CustomerFile, SaveFailure>;
type Failure = ApiFailure | SaveFailure;
type Outcome = Failure | { kind: 'currentVersion' };

interface CustomerFileFormProps {
  /** The file to edit. Without one the form creates. */
  file?: CustomerFile;
  save: (input: CustomerFileInput, getAccessToken: GetAccessToken, signal: AbortSignal) => Promise<SaveResult>;
  /** Replaces the file in the form, and what was typed. Gives the failure when it could not. */
  loadCurrent?: (signal: AbortSignal) => Promise<Failure | null>;
  /** The form has just been filled with the current version. */
  isCurrentVersion?: boolean;
  cancelTo: string;
}

const yesOrNo = [
  { code: 'yes', label: 'Yes' },
  { code: 'no', label: 'No' },
];

/**
 * The fields keep their own values, so every failure leaves what was typed as it is. The api is the only validator:
 * it gets the values as they are, and this form owns the wording of its answers.
 */
export function CustomerFileForm({ file, save, loadCurrent, isCurrentVersion, cancelTo }: CustomerFileFormProps) {
  const { getAccessToken } = useAuthSession();
  const navigate = useNavigate();
  const [outcome, setOutcome] = useState<Outcome | null>(isCurrentVersion ? { kind: 'currentVersion' } : null);
  const [isBusy, setIsBusy] = useState(false);
  const request = useRef<AbortController>(null);
  const summary = useRef<HTMLDivElement>(null);
  const isEdit = file !== undefined;
  const { errors, hasUnknown } = readErrors(outcome, isEdit);

  useEffect(
    () => () => {
      request.current?.abort();
      request.current = null;
    },
    [],
  );

  useEffect(() => {
    if (outcome) {
      summary.current?.focus();
    }
  }, [outcome]);

  /** One request at a time: a second click finds the first one's controller. */
  const run = async <T,>(work: (signal: AbortSignal) => Promise<T>): Promise<T | null> => {
    if (request.current) {
      return null;
    }

    const controller = (request.current = new AbortController());
    setIsBusy(true);
    const result = await work(controller.signal);
    if (controller.signal.aborted) {
      return null;
    }

    request.current = null;
    setIsBusy(false);
    return result;
  };

  const submit = async (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault();
    const input = inputFrom(new FormData(event.currentTarget));
    const result = await run((signal) => save(input, getAccessToken, signal));
    if (result?.kind === 'ok') {
      await navigate(`/customer-files/${result.value.id}`, { replace: true, state: { saved: true } });
    } else if (result) {
      setOutcome(result);
    }
  };

  const replaceWithCurrent = async () => {
    const failure = loadCurrent && (await run(loadCurrent));
    if (failure) {
      setOutcome(failure);
    }
  };

  const field = (name: FieldName, label: string) => ({ name, label, error: errors[name] });

  return (
    // Without its script a form would use GET and put every field in the address.
    <form
      method="post"
      noValidate
      autoComplete="off"
      className="max-w-xl space-y-6"
      onSubmit={(event) => void submit(event)}
    >
      <Message>Enter invented data only. Never enter the data of a real person.</Message>
      {outcome && (
        <Message tone={outcome.kind === 'currentVersion' ? 'info' : 'danger'} ref={summary} tabIndex={-1}>
          <Summary
            outcome={outcome}
            errors={errors}
            hasUnknown={hasUnknown}
            isEdit={isEdit}
            cancelTo={cancelTo}
            onLoadCurrent={() => void replaceWithCurrent()}
          />
          <MayBeYours failure={outcome} />
        </Message>
      )}
      <Group title="Personal details">
        <TextField {...field('givenName', 'Given name')} defaultValue={file?.givenName} />
        <TextField {...field('familyName', 'Family name')} defaultValue={file?.familyName} />
        <TextField {...field('dateOfBirth', 'Date of birth')} type="date" defaultValue={file?.dateOfBirth} />
        <Select {...field('nationality', 'Nationality')} options={countryOptions} defaultValue={file?.nationality} />
        <Select
          {...field('countryOfResidence', 'Country of residence')}
          options={countryOptions}
          defaultValue={file?.countryOfResidence}
        />
      </Group>
      <Group title="Identity document">
        <Select
          {...field('documentType', 'Document type')}
          options={optionsFor('documentType')}
          defaultValue={file?.documentType}
        />
        <Select
          {...field('documentIssuingCountry', 'Issuing country')}
          options={countryOptions}
          defaultValue={file?.documentIssuingCountry}
        />
        <TextField
          {...field('documentNumber', 'Document number')}
          hint={file && `The saved number ends in ${file.documentLast4}. Leave this empty to keep it.`}
        />
      </Group>
      <Group title="Declared risk data">
        <Select
          {...field('occupation', 'Occupation')}
          options={optionsFor('occupation')}
          defaultValue={file?.occupation}
        />
        <Select
          {...field('expectedMonthlyVolumeUsd', 'Expected monthly volume (USD)')}
          options={optionsFor('expectedMonthlyVolumeUsd')}
          defaultValue={file?.expectedMonthlyVolumeUsd}
        />
        <Select
          {...field('sourceOfFunds', 'Source of funds')}
          options={optionsFor('sourceOfFunds')}
          defaultValue={file?.sourceOfFunds}
        />
        <RadioGroup
          {...field('isPoliticallyExposed', 'Is the customer a politically exposed person?')}
          options={yesOrNo}
          defaultValue={file && (file.isPoliticallyExposed ? 'yes' : 'no')}
        />
      </Group>
      <div className="flex flex-wrap items-center gap-4">
        <Button type="submit" aria-disabled={isBusy}>
          Save
        </Button>
        <Link to={cancelTo}>Cancel</Link>
        <p role="status">{isBusy && 'Please wait…'}</p>
      </div>
    </form>
  );
}

function Group({ title, children }: { title: string; children: ReactNode }) {
  return (
    <fieldset className="space-y-4">
      <legend className="text-lg font-semibold">{title}</legend>
      {children}
    </fieldset>
  );
}

/** An empty number and an unanswered question are left out: the api then says "required", or keeps the saved number. */
function inputFrom(form: FormData): CustomerFileInput {
  const text = (name: FieldName) => {
    const value = form.get(name);
    return typeof value === 'string' ? value : '';
  };
  const number = text('documentNumber');
  const exposed = text('isPoliticallyExposed');

  return {
    givenName: text('givenName'),
    familyName: text('familyName'),
    dateOfBirth: text('dateOfBirth'),
    nationality: text('nationality'),
    countryOfResidence: text('countryOfResidence'),
    documentType: text('documentType'),
    documentIssuingCountry: text('documentIssuingCountry'),
    ...(number !== '' && { documentNumber: number }),
    occupation: text('occupation'),
    expectedMonthlyVolumeUsd: text('expectedMonthlyVolumeUsd'),
    sourceOfFunds: text('sourceOfFunds'),
    ...(exposed !== '' && { isPoliticallyExposed: exposed === 'yes' }),
  };
}

function readErrors(outcome: Outcome | null, isEdit: boolean): { errors: FieldErrors; hasUnknown: boolean } {
  const known = outcome?.kind === 'invalidFields' ? outcome.errors : [];
  const messages = known.map(({ field, code }) => messageForField(field, code, isEdit));
  return {
    errors: Object.fromEntries(messages.filter((message) => message !== null)),
    hasUnknown: messages.includes(null),
  };
}

interface SummaryProps {
  outcome: Outcome;
  errors: FieldErrors;
  hasUnknown: boolean;
  isEdit: boolean;
  cancelTo: string;
  onLoadCurrent: () => void;
}

function Summary({ outcome, errors, hasUnknown, isEdit, cancelTo, onLoadCurrent }: SummaryProps) {
  const { signIn } = useAuthSession();

  switch (outcome.kind) {
    case 'currentVersion':
      return <p>This is the current version of the file.</p>;
    case 'invalidFields':
      return (
        <>
          <p className="font-semibold">The file was not saved. Correct these fields:</p>
          <ul className="list-disc space-y-1 pl-6">
            {Object.entries(errors).map(([name, message]) => (
              <li key={name}>
                <a
                  href={`#${name}`}
                  onClick={(event) => {
                    // The address stays as it is.
                    event.preventDefault();
                    document.getElementById(name)?.focus();
                  }}
                >
                  {message}
                </a>
              </li>
            ))}
            {hasUnknown && <li>The api refused a value for a reason that this page does not know.</li>}
          </ul>
        </>
      );
    case 'staleVersion':
      return (
        <>
          <p className="font-semibold">The file was not saved. Somebody changed it after you opened it.</p>
          <p>What you typed is still here. Loading the current version replaces it.</p>
          <Button variant="secondary" onClick={onLoadCurrent}>
            Load the current version
          </Button>
        </>
      );
    case 'notADraft':
      return (
        <>
          <p className="font-semibold">
            The file was not saved. It was submitted or decided, so nobody can edit it now.
          </p>
          <p>
            <Link to={cancelTo}>Open the file</Link>
          </p>
        </>
      );
    case 'duplicateDocument':
      return (
        <>
          <p className="font-semibold">The file was not saved. This document already has a customer file.</p>
          <p>
            <Link to={`/customer-files/${outcome.existingId}`}>Open the existing file</Link>
          </p>
        </>
      );
    case 'notFound':
      return <p>The file was not saved, because it does not exist any more.</p>;
    case 'signInAgain':
      return (
        <>
          <p className="font-semibold">Your session is no longer valid, so nothing was saved.</p>
          <p>What you typed is still here. Signing in again clears the form.</p>
          <Button onClick={() => void signIn()}>Sign in again</Button>
        </>
      );
    case 'notAllowed':
      return <p>The file was not saved. Your account is not allowed to save customer files.</p>;
    case 'unavailable':
      return (
        <>
          <p className="font-semibold">{messageFor(outcome, '')}</p>
          <p>What you typed is still here. Save it again when you want.</p>
          {/* Only the number tells the first file from the second (ADR-0025). */}
          {!isEdit && <p>Keep the same document number: then it cannot be saved twice.</p>}
        </>
      );
    case 'tooManyRequests':
    case 'error':
      return <p>{messageFor(outcome, 'There was no usable answer, so the file may not be saved. Try again.')}</p>;
  }
}
