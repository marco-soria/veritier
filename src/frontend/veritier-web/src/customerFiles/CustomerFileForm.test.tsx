import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { SignInRequiredError } from '../auth/AuthSession.ts';
import { accessOf, answers, customerFile, fileId, renderApp, sentBody, settled } from '../testSupport.tsx';

const signedIn = { state: 'signedIn' } as const;
const typed = { 'Given name': 'Qwertina', 'Family name': 'Samplename', 'Document number': 'ZZ-999 888' };

async function openNew(...responses: Parameters<typeof answers>) {
  const fetchMock = answers(accessOf('Analyst'), ...responses);
  const app = renderApp('/customer-files/new', signedIn);
  await screen.findByRole('heading', { level: 1, name: 'New customer file' });
  return { fetchMock, ...app };
}

async function openEdit(...responses: Parameters<typeof answers>) {
  const fetchMock = answers(accessOf('Reviewer'), Response.json(customerFile), ...responses);
  const app = renderApp(`/customer-files/${fileId}/edit`, signedIn);
  await screen.findByLabelText('Given name');
  return { fetchMock, ...app };
}

async function type() {
  for (const [label, text] of Object.entries(typed)) {
    await userEvent.clear(screen.getByLabelText(label));
    await userEvent.type(screen.getByLabelText(label), text);
  }
  await userEvent.selectOptions(screen.getByLabelText('Nationality'), 'Chile');
  await userEvent.click(screen.getByRole('radio', { name: 'Yes' }));
}

function expectTyped() {
  for (const [label, text] of Object.entries(typed)) {
    expect(screen.getByLabelText(label)).toHaveValue(text);
  }
  expect(screen.getByLabelText('Nationality')).toHaveValue('CL');
  expect(screen.getByRole('radio', { name: 'Yes' })).toBeChecked();
}

const save = () => userEvent.click(screen.getByRole('button', { name: 'Save' }));
const problem = (status: number, body: object) => Response.json(body, { status });
const invalid = (...errors: [field: string, code: string][]) =>
  problem(400, { code: 'invalid_fields', errors: errors.map(([field, code]) => ({ field, code })) });

describe('the form', () => {
  it('protects personal data in the browser', async () => {
    await openNew();

    const form = screen.getByLabelText('Given name').closest('form');
    expect(form).toHaveAttribute('method', 'post');
    expect(screen.getByText(/invented data only/)).toBeVisible();
    for (const label of ['Given name', 'Family name', 'Date of birth', 'Document number']) {
      expect(screen.getByLabelText(label)).toHaveAttribute('autocomplete', 'off');
      expect(screen.getByLabelText(label)).toHaveAttribute('spellcheck', 'false');
    }
    expect(form?.querySelectorAll('select:not([autocomplete="off"])')).toHaveLength(0);
  });

  it('preselects nothing, and leaves unanswered questions out', async () => {
    const { fetchMock } = await openNew(invalid(['isPoliticallyExposed', 'required']));

    for (const control of [...screen.getAllByRole('combobox'), ...screen.getAllByRole('textbox')]) {
      expect(control).toHaveValue('');
    }
    for (const radio of screen.getAllByRole('radio')) {
      expect(radio).not.toBeChecked();
    }
    await save();

    await screen.findByText(/was not saved/);
    expect(sentBody(fetchMock, 1)).not.toHaveProperty('documentNumber');
    expect(sentBody(fetchMock, 1)).not.toHaveProperty('isPoliticallyExposed');
    expect(sentBody(fetchMock, 1)).toMatchObject({ givenName: '', nationality: '' });
  });

  it('sends what was typed, then shows the file and says once that it was saved', async () => {
    const { fetchMock } = await openNew(
      Response.json(customerFile, { status: 201 }),
      Response.json(customerFile),
      Response.json(customerFile),
    );
    await type();
    await save();

    expect(await screen.findByText('The file was saved.')).toBeVisible();
    expect(sentBody(fetchMock, 1)).toMatchObject({
      givenName: 'Qwertina',
      documentNumber: 'ZZ-999 888',
      nationality: 'CL',
      isPoliticallyExposed: true,
    });
    expect(screen.getByRole('heading', { level: 1 })).toHaveFocus();
  });

  it('leads from the summary to each field, and keeps what was typed', async () => {
    await openNew(
      invalid(['givenName', 'too_long'], ['isPoliticallyExposed', 'required'], ['givenName', 'new_code']),
      invalid(['dateOfBirth', 'under_age']),
    );
    await type();
    await save();

    const link = await screen.findByRole('link', { name: 'The given name is too long. Shorten it.' });
    expect(link.closest('[tabindex="-1"]')).toHaveFocus();
    expect(screen.getByText(/reason that this page does not know/)).toBeVisible();
    const field = screen.getByLabelText('Given name');
    expect(field).toBeInvalid();
    expect(field).toHaveAccessibleDescription('The given name is too long. Shorten it.');
    expect(screen.getByLabelText('Family name')).toBeValid();
    expect(screen.getByRole('radiogroup')).toHaveAttribute('aria-invalid', 'true');
    expectTyped();

    await userEvent.click(link);
    expect(field).toHaveFocus();
    await userEvent.click(screen.getByRole('link', { name: /politically exposed/ }));
    expect(screen.getAllByRole('radio')[0]).toHaveFocus();

    await save();
    const second = await screen.findByRole('link', { name: /Only an adult/ });
    expect(second.closest('[tabindex="-1"]')).toHaveFocus();
    expect(field).toBeValid();
  });

  it.each([
    [() => problem(403, {}), /not allowed to save/],
    [() => new Response(null, { status: 429, headers: { 'Retry-After': '9' } }), /Try again in 9 s/],
    [() => problem(500, { title: 'Text from the server' }), /no usable answer/],
    [() => Response.json({ id: 'broken' }), /no usable answer/],
    [() => () => Promise.reject(new TypeError('offline')), /cannot be reached now. It may have been saved/],
    [() => problem(404, { code: 'customer_file_not_found' }), /does not exist any more/],
    [() => problem(409, { code: 'duplicate_document', existingId: fileId }), /already has a customer file/],
    [() => problem(409, { code: 'stale_version' }), /Somebody changed it/],
    [() => problem(409, { code: 'not_a_draft' }), /submitted or decided/],
  ])('keeps what was typed after failure %#', async (answer, message) => {
    await openNew(answer());
    await type();
    await save();

    expect((await screen.findByText(message)).closest('[tabindex="-1"]')).toHaveFocus();
    expect(screen.queryByText(/Text from the server/)).not.toBeInTheDocument();
    expectTyped();
  });

  it('says that the change in the way may be the one whose answer was lost', async () => {
    const duplicate = () => problem(409, { code: 'duplicate_document', existingId: fileId });
    const { fetchMock } = await openNew(problem(503, { code: 'unavailable' }), duplicate(), duplicate());
    await type();
    await save();
    await screen.findByText(/It may have been saved/);
    expect(screen.getByText('Keep the same document number: then it cannot be saved twice.')).toBeVisible();
    expectTyped();
    await settled();
    // A write is never sent by itself.
    const sent = fetchMock.mock.calls.length;

    await save();
    expect(await screen.findByText(/^It may be your own change/)).toBeVisible();
    expect(fetchMock).toHaveBeenCalledTimes(sent + 1);

    // The next one has nothing to do with it.
    await save();
    await settled();
    expect(screen.queryByText(/^It may be your own change/)).not.toBeInTheDocument();
  });

  it('links to the file that has the document', async () => {
    await openNew(problem(409, { code: 'duplicate_document', existingId: fileId }));
    await save();

    expect(await screen.findByRole('link', { name: 'Open the existing file' })).toHaveAttribute(
      'href',
      `/customer-files/${fileId}`,
    );
  });

  it.each(['the api', 'Entra'])('waits for the user when %s asks for a new sign-in', async (who) => {
    const { session, fetchMock } = await openNew(new Response(null, { status: 401 }));
    if (who === 'Entra') {
      vi.mocked(session.getAccessToken).mockRejectedValue(new SignInRequiredError());
    }
    await type();
    await save();

    expect(await screen.findByText(/Signing in again clears the form/)).toBeVisible();
    expect(session.getAccessToken).toHaveBeenLastCalledWith({ redirect: false });
    expect(session.signIn).not.toHaveBeenCalled();
    await settled();
    expect(fetchMock).toHaveBeenCalledTimes(who === 'Entra' ? 1 : 2);
    expectTyped();

    await userEvent.click(screen.getByRole('button', { name: 'Sign in again' }));
    expect(session.signIn).toHaveBeenCalledOnce();
  });

  it('sends one request for two clicks', async () => {
    let answer: (response: Response) => void = () => undefined;
    const { fetchMock } = await openNew(
      new Promise<Response>((resolve) => {
        answer = resolve;
      }),
      Response.json(customerFile),
    );

    await userEvent.dblClick(screen.getByRole('button', { name: 'Save' }));
    expect(screen.getByText('Please wait…')).toBeVisible();
    await save();
    await settled();
    expect(fetchMock).toHaveBeenCalledTimes(2);

    answer(Response.json(customerFile));
    expect(await screen.findByText('The file was saved.')).toBeVisible();
  });
});

describe('an edit', () => {
  it('starts with the current values, and keeps the number when it is empty', async () => {
    const { fetchMock } = await openEdit(Response.json(customerFile), Response.json(customerFile));

    expect(document.title).toBe('Edit customer file · VeriTier');
    expect(screen.getByLabelText('Date of birth')).toHaveValue('1990-02-03');
    expect(screen.getByLabelText('Country of residence')).toHaveValue('BR');
    expect(screen.getByRole('radio', { name: 'No' })).toBeChecked();
    const number = screen.getByLabelText('Document number');
    expect(number).toHaveValue('');
    expect(number).toHaveAccessibleDescription(/ends in 3456/);
    await save();

    await waitFor(() => {
      expect(fetchMock.mock.calls[2]?.[1]?.method).toBe('PUT');
    });
    expect(sentBody(fetchMock, 2)).toMatchObject({ version: 3, givenName: 'Zyxwina', isPoliticallyExposed: false });
    expect(sentBody(fetchMock, 2)).not.toHaveProperty('documentNumber');
  });

  it('says nothing about the document number when the answer was lost', async () => {
    await openEdit(problem(503, { code: 'unavailable' }));
    await save();

    expect(await screen.findByText(/It may have been saved/)).toBeVisible();
    expect(screen.queryByText(/Keep the same document number/)).not.toBeInTheDocument();
  });

  it('keeps what was typed after a stale version until the user loads the current one', async () => {
    const stale = () => problem(409, { code: 'stale_version' });
    const { fetchMock } = await openEdit(
      stale(),
      new Response(null, { status: 500 }),
      stale(),
      Response.json({ ...customerFile, version: 4, givenName: 'Currentina' }),
      Response.json(customerFile),
      Response.json(customerFile),
    );
    const loadCurrent = async () =>
      userEvent.click(await screen.findByRole('button', { name: 'Load the current version' }));
    await type();
    await save();

    await loadCurrent();
    expect(await screen.findByText(/no usable answer/)).toBeVisible();
    expectTyped();

    await save();
    await loadCurrent();
    const notice = await screen.findByText('This is the current version of the file.');
    expect(notice.parentElement).toHaveFocus();
    expect(screen.getByLabelText('Given name')).toHaveValue('Currentina');
    expect(screen.getByLabelText('Document number')).toHaveValue('');

    await save();
    await screen.findByText('The file was saved.');
    expect(sentBody(fetchMock, 6)).toMatchObject({ version: 4, givenName: 'Currentina' });
  });
});

describe('an edit of a file that cannot be edited', () => {
  const submitted = { ...customerFile, status: 'Submitted' };
  const openFile = () => screen.getByRole('link', { name: 'Open the file' });

  it('explains itself instead of showing the form', async () => {
    answers(accessOf('Analyst'), Response.json(submitted));
    renderApp(`/customer-files/${fileId}/edit`, signedIn);

    expect(await screen.findByText(/submitted or decided/)).toBeVisible();
    expect(openFile()).toHaveAttribute('href', `/customer-files/${fileId}`);
    expect(screen.queryByRole('textbox')).not.toBeInTheDocument();
    expect(screen.getByRole('heading', { level: 1 })).toHaveFocus();
  });

  it('explains itself when somebody submits the file while the form is open', async () => {
    await openEdit(problem(409, { code: 'stale_version' }), Response.json({ ...submitted, version: 4 }));
    await save();
    await userEvent.click(await screen.findByRole('button', { name: 'Load the current version' }));

    const message = await screen.findByText(/submitted or decided/);
    expect(message.parentElement).toHaveFocus();
    expect(openFile()).toBeVisible();
    expect(screen.queryByRole('textbox')).not.toBeInTheDocument();
  });

  it('links to the file when the api refuses the edit', async () => {
    await openEdit(problem(409, { code: 'not_a_draft' }));
    await save();

    await screen.findByText(/submitted or decided/);
    expect(openFile()).toHaveAttribute('href', `/customer-files/${fileId}`);
  });
});

describe('the pages that write', () => {
  it.each([
    ['/customer-files/new', []],
    ['/customer-files/new', ['Admin']],
    [`/customer-files/${fileId}/edit`, []],
    [`/customer-files/${fileId}/edit`, ['Admin']],
  ])('%s explains itself to %j and asks the api for nothing', async (path, roles) => {
    const fetchMock = answers(accessOf(...roles));
    renderApp(path, signedIn);

    const main = within(screen.getByRole('main'));
    expect(await main.findByText(/Only an analyst or a reviewer/)).toBeVisible();
    expect(main.queryByRole('textbox')).not.toBeInTheDocument();
    expect(fetchMock).toHaveBeenCalledOnce();
  });
});
