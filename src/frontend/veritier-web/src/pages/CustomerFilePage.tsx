import { useCallback, type ReactNode } from 'react';
import { Link, useParams } from 'react-router';
import { canPrepareFiles, useMyAccess } from '../access/MyAccess.tsx';
import type { GetAccessToken } from '../api/client.ts';
import { getCustomerFile, type CustomerFile } from '../api/customerFiles.ts';
import { useLoad } from '../api/useLoad.ts';
import { buttonClass } from '../components/ui/Button.tsx';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { Time } from '../components/Time.tsx';
import { formatDate } from '../customerFiles/dates.ts';
import { countryName, labelFor } from '../customerFiles/labels.ts';
import { PageHeading } from '../layout/PageHeading.tsx';

export function CustomerFilePage() {
  const { id = '' } = useParams();
  return <Detail key={id} id={id} />;
}

function Detail({ id }: { id: string }) {
  const load = useCallback(
    (getAccessToken: GetAccessToken, signal: AbortSignal) => getCustomerFile(id, getAccessToken, signal),
    [id],
  );
  const [result, reload] = useLoad(load);
  const canEdit = canPrepareFiles(useMyAccess());

  if (result?.kind === 'notFound') {
    return <FileNotFound />;
  }

  const file = result?.kind === 'ok' ? result.value : null;
  return (
    <>
      <PageHeading title="Customer file">{file ? `${file.givenName} ${file.familyName}` : 'Customer file'}</PageHeading>
      <LoadStatus
        result={result}
        loading="Loading the customer file…"
        error="The customer file could not be loaded."
        onRetry={reload}
      />
      {file && (
        <>
          {canEdit && (
            <p>
              <Link to={`/customer-files/${file.id}/edit`} className={buttonClass()}>
                Edit
              </Link>
            </p>
          )}
          <Fields file={file} />
        </>
      )}
      <p>
        <Link to="/customer-files">All customer files</Link>
      </p>
    </>
  );
}

export function FileNotFound() {
  return (
    <>
      <PageHeading>Customer file not found</PageHeading>
      <p>
        There is no customer file at this address. <Link to="/customer-files">All customer files</Link>
      </p>
    </>
  );
}

function Fields({ file }: { file: CustomerFile }) {
  return (
    <>
      <Group title="Personal details">
        <Field name="Given name">{file.givenName}</Field>
        <Field name="Family name">{file.familyName}</Field>
        <Field name="Date of birth">
          <time dateTime={file.dateOfBirth}>{formatDate(file.dateOfBirth)}</time>
        </Field>
        <Field name="Nationality">{countryName(file.nationality)}</Field>
        <Field name="Country of residence">{countryName(file.countryOfResidence)}</Field>
      </Group>
      <Group title="Identity document">
        <Field name="Type">{labelFor('documentType', file.documentType)}</Field>
        <Field name="Issuing country">{countryName(file.documentIssuingCountry)}</Field>
        <Field name="Number">ends in {file.documentLast4}</Field>
      </Group>
      <Group title="Declared risk data">
        <Field name="Occupation">{labelFor('occupation', file.occupation)}</Field>
        <Field name="Expected monthly volume (USD)">
          {labelFor('expectedMonthlyVolumeUsd', file.expectedMonthlyVolumeUsd)}
        </Field>
        <Field name="Source of funds">{labelFor('sourceOfFunds', file.sourceOfFunds)}</Field>
        <Field name="Politically exposed person">{file.isPoliticallyExposed ? 'Yes' : 'No'}</Field>
      </Group>
      <Group title="File">
        <Field name="Status">{labelFor('status', file.status)}</Field>
        <Field name="Created">
          <Time value={file.createdAt} />
        </Field>
        <Field name="Updated">
          <Time value={file.updatedAt} />
        </Field>
      </Group>
    </>
  );
}

function Group({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section>
      <h2>{title}</h2>
      <dl className="mt-2 divide-y divide-line border-y border-line">{children}</dl>
    </section>
  );
}

function Field({ name, children }: { name: string; children: ReactNode }) {
  return (
    <div className="gap-4 py-2 sm:grid sm:grid-cols-[1fr_2fr]">
      <dt className="text-ink-muted">{name}</dt>
      <dd className="min-w-0 wrap-break-word">{children}</dd>
    </div>
  );
}
