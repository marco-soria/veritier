import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';
import { Link, useLocation, useNavigate, useParams } from 'react-router';
import { canPrepareFiles, canRunRetention, useMyAccess } from '../access/MyAccess.tsx';
import { isRecord, type GetAccessToken } from '../api/client.ts';
import {
  erasedName,
  getCustomerFile,
  isEditable,
  isErased,
  type CustomerFile,
  type ErasedFile,
} from '../api/customerFiles.ts';
import { useLoad } from '../api/useLoad.ts';
import { History } from '../audit/History.tsx';
import { CaseOfFile } from '../cases/CaseOfFile.tsx';
import { useCaseOfFile } from '../cases/useCaseOfFile.ts';
import { buttonClass } from '../components/ui/Button.tsx';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { Message } from '../components/ui/Message.tsx';
import { Time } from '../components/Time.tsx';
import { Decision, InformationRequested } from '../customerFiles/Decision.tsx';
import { Explanation } from '../customerFiles/Explanation.tsx';
import { canBeEnded, EndRelationship, EraseDraft, Final } from '../customerFiles/FinalSteps.tsx';
import { InReview, NextReview } from '../customerFiles/Review.tsx';
import { SubmitFile } from '../customerFiles/SubmitFile.tsx';
import { formatDate } from '../customerFiles/dates.ts';
import { countryName, labelFor } from '../customerFiles/labels.ts';
import { useDecisionFacts } from '../customerFiles/useDecisionFacts.ts';
import { useReviewOptions } from '../customerFiles/useReviewOptions.ts';
import { PageHeading } from '../layout/PageHeading.tsx';

export function CustomerFilePage() {
  const { id = '' } = useParams();
  return <Detail key={id} id={id} />;
}

type Step = 'submission' | 'decision' | 'review' | 'end' | 'erasure';

interface Change {
  file: CustomerFile | ErasedFile;
  step: Step;
  /** The version whose case and explanation the page shows. Only a submission changes them. */
  shownVersion: number;
}

function Detail({ id }: { id: string }) {
  const load = useCallback(
    (getAccessToken: GetAccessToken, signal: AbortSignal) => getCustomerFile(id, getAccessToken, signal),
    [id],
  );
  const [result, reload] = useLoad(load);
  const isSaved = useSavedNotice();
  // The answer of the user's own step replaces what was loaded.
  const [changed, setChanged] = useState<Change | null>(null);

  if (result?.kind === 'notFound') {
    return <FileNotFound />;
  }

  const file = changed?.file ?? (result?.kind === 'ok' ? result.value : null);
  const loadCurrent = () => {
    setChanged(null);
    reload();
  };
  return (
    <>
      <PageHeading title="Customer file">{file ? nameOf(file) : 'Customer file'}</PageHeading>
      <LoadStatus
        result={result}
        loading="Loading the customer file…"
        error="The customer file could not be loaded."
        onRetry={reload}
      />
      <div role="status">{file && isSaved && !changed && <Message>The file was saved.</Message>}</div>
      {file && isErased(file) && (
        <>
          {changed && <ChangedNotice file={file} step={changed.step} />}
          <Erased file={file} />
        </>
      )}
      {file && !isErased(file) && (
        // Another submission has another case and explanation.
        <Loaded
          key={changed?.shownVersion ?? file.version}
          file={file}
          notice={changed && <ChangedNotice file={changed.file} step={changed.step} />}
          onChanged={(next, step) => {
            setChanged({
              file: next,
              step,
              shownVersion: step === 'submission' ? next.version : (changed?.shownVersion ?? file.version),
            });
          }}
          onLoadCurrent={loadCurrent}
        />
      )}
      <p>
        <Link to="/customer-files">All customer files</Link>
      </p>
    </>
  );
}

const nameOf = (file: CustomerFile | ErasedFile) =>
  isErased(file) ? erasedName(file) : `${file.givenName} ${file.familyName}`;

function Erased({ file }: { file: ErasedFile }) {
  return (
    <>
      <Message>
        <p className="font-semibold">This file was erased.</p>
        {file.erasure && (
          <p>
            Erased <Time value={file.erasure.erasedAt} />. {labelFor('erasureBasis', file.erasure.basis)}.
          </p>
        )}
        <p>The data of the customer is gone. Only the history is left.</p>
      </Message>
      <History fileId={file.id} isErased />
    </>
  );
}

interface LoadedProps {
  file: CustomerFile;
  notice: ReactNode;
  onChanged: (file: CustomerFile | ErasedFile, step: Step) => void;
  onLoadCurrent: () => void;
}

function Loaded({ file, notice, onChanged, onLoadCurrent }: LoadedProps) {
  const access = useMyAccess();
  const canPrepare = canPrepareFiles(access);
  const reviewCase = useCaseOfFile(file);
  const [caseFacts, reloadCase] = reviewCase;
  const [facts, reloadFacts] = useDecisionFacts(file, reviewCase);
  const [reviewOptions, reloadReviewOptions] = useReviewOptions(file);

  return (
    <>
      {notice}
      {(file.status === 'Closed' || file.status === 'Rejected') && <Final file={file} />}
      {file.status === 'InformationRequested' && <InformationRequested facts={facts} />}
      {file.status === 'InReview' && <InReview options={reviewOptions} onRetry={reloadReviewOptions} />}
      {file.status === 'Approved' && (
        <NextReview
          file={file}
          options={reviewOptions}
          onRetry={reloadReviewOptions}
          onStarted={(next) => {
            onChanged(next, 'review');
          }}
          onLoadCurrent={onLoadCurrent}
        />
      )}
      {canPrepare && isEditable(file) && (
        <div className="space-y-4">
          <p>
            <Link to={`/customer-files/${file.id}/edit`} className={buttonClass('secondary')}>
              Edit
            </Link>
          </p>
          <SubmitFile
            file={file}
            onSubmitted={(next) => {
              onChanged(next, 'submission');
            }}
            onLoadCurrent={onLoadCurrent}
          />
        </div>
      )}
      {file.status !== 'Draft' && <CaseOfFile result={caseFacts} onRetry={reloadCase} />}
      {file.tier !== null && file.points !== null && (
        <section className="space-y-4">
          <h2>Due-diligence tier</h2>
          <p className="text-xl font-bold">
            {labelFor('dueDiligenceTier', file.tier)}, {file.points} points
          </p>
          {file.status === 'InformationRequested' && (
            <p>This is the tier of the earlier submission. Submitting the file again calculates it again.</p>
          )}
          {file.status === 'InReview' && (
            <p>This is the tier of the earlier approval. Submitting the file again calculates it again.</p>
          )}
          <Explanation fileId={file.id} />
        </section>
      )}
      {file.status !== 'Draft' && (
        <Decision
          file={file}
          facts={facts}
          onRetry={reloadFacts}
          onDecided={(next) => {
            onChanged(next, 'decision');
          }}
          onLoadCurrent={onLoadCurrent}
        />
      )}
      <Fields file={file} />
      {canPrepare && canBeEnded(file) && (
        <EndRelationship
          file={file}
          options={reviewOptions}
          onDone={(next) => {
            onChanged(next, 'end');
          }}
          onLoadCurrent={onLoadCurrent}
        />
      )}
      {file.status === 'Draft' && canRunRetention(access) && (
        <EraseDraft
          file={file}
          onDone={(next) => {
            onChanged(next, 'erasure');
          }}
          onLoadCurrent={onLoadCurrent}
        />
      )}
      <History key={file.version} fileId={file.id} />
    </>
  );
}

const decided = new Map([
  ['Approved', 'You approved the file.'],
  ['Rejected', 'You rejected the file.'],
  ['InformationRequested', 'You sent the file back to be corrected.'],
]);

/** The buttons that had the focus are gone. */
function ChangedNotice({ file, step }: Pick<Change, 'file' | 'step'>) {
  const message = useRef<HTMLDivElement>(null);
  useEffect(() => {
    message.current?.focus();
  }, []);

  return (
    <Message ref={message} tabIndex={-1}>
      {step === 'decision' && (decided.get(file.status) ?? 'The decision was saved.')}
      {step === 'submission' && 'The file was submitted.'}
      {step === 'end' && 'You ended the relationship with this customer.'}
      {step === 'erasure' && 'You erased the data of this customer.'}
      {step === 'review' && 'You started the review. Check the file, and submit it again.'}
    </Message>
  );
}

/** The form says once that it saved. Then the note leaves the history entry, so that a reload does not repeat it. */
function useSavedNotice(): boolean {
  const { state, pathname } = useLocation() as { state: unknown; pathname: string };
  const navigate = useNavigate();
  const isSaved = isRecord(state) && state.saved === true;
  const [wasSaved] = useState(isSaved);

  useEffect(() => {
    if (isSaved) {
      void navigate(pathname, { replace: true, state: null });
    }
  }, [isSaved, navigate, pathname]);

  return wasSaved;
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
        {file.nextReviewOn !== null && file.status !== 'Closed' && (
          <Field name={file.status === 'Approved' ? 'Next review' : 'Next review, from the earlier approval'}>
            <time dateTime={file.nextReviewOn}>{formatDate(file.nextReviewOn)}</time>
          </Field>
        )}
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
