import { useCallback, useState } from 'react';
import { Link, useParams } from 'react-router';
import type { GetAccessToken } from '../api/client.ts';
import {
  editCustomerFile,
  getCustomerFile,
  isEditable,
  isErased,
  type CustomerFile,
  type ErasedFile,
} from '../api/customerFiles.ts';
import { useLoad } from '../api/useLoad.ts';
import { useAuthSession } from '../auth/AuthSession.ts';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { Message } from '../components/ui/Message.tsx';
import { CustomerFileForm } from '../customerFiles/CustomerFileForm.tsx';
import { PageHeading } from '../layout/PageHeading.tsx';
import { FileNotFound } from './CustomerFilePage.tsx';

export function EditCustomerFilePage() {
  const { id = '' } = useParams();
  return <Edit key={id} id={id} />;
}

function Edit({ id }: { id: string }) {
  const load = useCallback(
    (getAccessToken: GetAccessToken, signal: AbortSignal) => getCustomerFile(id, getAccessToken, signal),
    [id],
  );
  const [result, reload] = useLoad(load);

  if (result?.kind === 'notFound') {
    return <FileNotFound />;
  }

  return (
    <>
      <PageHeading>Edit customer file</PageHeading>
      <LoadStatus
        result={result}
        loading="Loading the customer file…"
        error="The customer file could not be loaded."
        onRetry={reload}
      />
      {result?.kind === 'ok' && <EditForm loaded={result.value} />}
    </>
  );
}

const takeFocus = (element: HTMLElement | null) => element?.focus();

function EditForm({ loaded }: { loaded: CustomerFile | ErasedFile }) {
  const { getAccessToken } = useAuthSession();
  const [{ file, reloads }, setCurrent] = useState({ file: loaded, reloads: 0 });

  if (isErased(file) || !isEditable(file)) {
    // After a reload in the form the focus was on a button that is gone.
    return (
      <Message tabIndex={-1} ref={reloads > 0 ? takeFocus : undefined}>
        <p>
          {isErased(file)
            ? 'This file was erased, so nobody can edit it.'
            : 'This file was submitted or decided, so nobody can edit it now.'}
        </p>
        <p>
          <Link to={`/customer-files/${file.id}`}>Open the file</Link>
        </p>
      </Message>
    );
  }

  return (
    <CustomerFileForm
      // A new form for each load, with the values of that version.
      key={reloads}
      file={file}
      save={(input, ...rest) => editCustomerFile(file.id, { ...input, version: file.version }, ...rest)}
      loadCurrent={async (signal) => {
        const result = await getCustomerFile(file.id, getAccessToken, signal);
        if (result.kind !== 'ok') {
          return result;
        }

        if (!signal.aborted) {
          setCurrent({ file: result.value, reloads: reloads + 1 });
        }
        return null;
      }}
      isCurrentVersion={reloads > 0}
      cancelTo={`/customer-files/${file.id}`}
    />
  );
}
