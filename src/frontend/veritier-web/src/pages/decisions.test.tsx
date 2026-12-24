import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import {
  accessOf,
  answers,
  assessment,
  decisionAnswers,
  fileId,
  noCase,
  pastDecision,
  possibleDecisions,
  refusedDecisions,
  renderApp,
  sentBody,
  submittedFile,
  waitingFile,
} from '../testSupport.tsx';

const signedIn = { state: 'signedIn' } as const;
const problem = (status: number, body: object) => Response.json(body, { status });

/** The requests before a decision: access, file, case, assessment, options and decisions. */
const loads = 6;

async function openFile(
  options: object[],
  {
    file = submittedFile,
    items = [],
    roles = ['Reviewer'],
  }: { file?: object; items?: object[]; roles?: string[] } = {},
  ...responses: Parameters<typeof answers>
) {
  const fetchMock = answers(
    accessOf(...roles),
    Response.json(file),
    noCase(),
    Response.json(assessment),
    ...decisionAnswers(options, items),
    ...responses,
  );
  renderApp(`/customer-files/${fileId}`, signedIn);
  const heading = await screen.findByRole('heading', { level: 2, name: 'Decision' });
  await screen.findByRole('table', { name: 'Points by factor' });
  await vi.waitFor(() => {
    expect(screen.queryByText('Loading the decision…')).not.toBeInTheDocument();
  });
  const section = heading.closest('section');
  if (!section) {
    throw new Error('The heading has no section.');
  }
  return { fetchMock, section: within(section) };
}

const choose = (name: string) => userEvent.click(screen.getByRole('radio', { name }));
const decide = () => userEvent.click(screen.getByRole('button', { name: 'Decide' }));
const after = (change: object, items: object[]) => [
  Response.json({ ...submittedFile, version: 5, ...change }),
  noCase(),
  Response.json(assessment),
  ...decisionAnswers(refusedDecisions('not_submitted'), items),
];

describe('deciding', () => {
  it('approves in two steps and shows the next review', async () => {
    const { fetchMock } = await openFile(
      possibleDecisions,
      {},
      ...after({ status: 'Approved', nextReviewOn: '2027-12-23' }, [
        { ...pastDecision, kind: 'Approve', reason: null, byYou: true, nextReviewOn: '2027-12-23' },
      ]),
    );
    await choose('Approve');
    expect(screen.queryByRole('combobox')).not.toBeInTheDocument();
    await decide();

    const question = screen.getByRole('group', { name: 'Approve?' });
    expect(question).toHaveFocus();
    expect(question).toHaveTextContent('Its next review is on 23 December 2027. This cannot be undone.');
    expect(screen.getByRole('radio', { name: 'Approve' })).toBeDisabled();
    expect(fetchMock).toHaveBeenCalledTimes(loads);
    await userEvent.click(screen.getByRole('button', { name: 'Yes, approve it' }));

    expect(await screen.findByText('You approved the file.')).toHaveFocus();
    expect(sentBody(fetchMock, loads)).toEqual({ version: 4, kind: 'Approve' });
    expect(await screen.findByText(/The next review is on 23 December 2027/)).toBeVisible();
    expect(await screen.findByText(/by you$/)).toBeVisible();
    expect(screen.queryByRole('radio')).not.toBeInTheDocument();
  });

  it('rejects with a reason, and says that it is final', async () => {
    const { fetchMock } = await openFile(
      possibleDecisions,
      {},
      ...after({ status: 'Rejected' }, [{ ...pastDecision, kind: 'Reject', reason: 'RiskTooHigh' }]),
    );
    await choose('Reject');
    await decide();
    expect((await screen.findByText('Choose a reason first.')).parentElement).toHaveFocus();
    await userEvent.selectOptions(screen.getByLabelText('Reason'), 'The risk is too high');
    await decide();

    const question = screen.getByRole('group', { name: 'Reject?' });
    expect(question).toHaveTextContent('This is final: nobody can edit it or decide on it again.');
    expect(question).toHaveTextContent('Reason: the risk is too high.');
    await userEvent.click(screen.getByRole('button', { name: 'Yes, reject it' }));

    expect(await screen.findByText('You rejected the file.')).toHaveFocus();
    expect(sentBody(fetchMock, loads)).toEqual({ version: 4, kind: 'Reject', reason: 'RiskTooHigh' });
  });

  it('forgets the reason of another decision', async () => {
    await openFile(possibleDecisions);
    await choose('Reject');
    await userEvent.selectOptions(screen.getByLabelText('Reason'), 'The risk is too high');
    await choose('Request information');

    expect(screen.getByLabelText('What has to be corrected?')).toHaveDisplayValue('Choose…');
    await decide();
    expect(await screen.findByText('Choose a reason first.')).toBeVisible();
  });

  it('needs a choice first', async () => {
    const { fetchMock } = await openFile(possibleDecisions);
    await decide();

    expect((await screen.findByText('Choose a decision first.')).parentElement).toHaveFocus();
    expect(fetchMock).toHaveBeenCalledTimes(loads);
  });

  it('needs the statement when the api asks for it', async () => {
    const [approve, ...others] = possibleDecisions;
    const { fetchMock } = await openFile(
      [{ ...approve, needsStatement: true }, ...others],
      {},
      ...after({ status: 'Approved' }, [{ ...pastDecision, kind: 'Approve', reason: null, statement: true }]),
    );
    await choose('Approve');
    await decide();
    expect(await screen.findByText('Confirm the statement about the unclear hits first.')).toBeVisible();
    await userEvent.click(screen.getByRole('checkbox', { name: /marked as unclear are other people/ }));
    await decide();
    await userEvent.click(screen.getByRole('button', { name: 'Yes, approve it' }));

    expect(await screen.findByText(/^With the statement that the unclear hits/)).toBeVisible();
    expect(sentBody(fetchMock, loads)).toEqual({ version: 4, kind: 'Approve', statement: true });
  });

  it('sends the file back, and then offers to correct it', async () => {
    await openFile(possibleDecisions, {}, ...after({ status: 'InformationRequested' }, [pastDecision]));
    await choose('Request information');
    await userEvent.selectOptions(screen.getByLabelText('What has to be corrected?'), 'Identity details');
    await decide();
    expect(screen.getByRole('group', { name: 'Request information?' })).toHaveTextContent(
      'The file goes back to be corrected.',
    );
    await userEvent.click(screen.getByRole('button', { name: 'Yes, send it back' }));

    expect(await screen.findByText('You sent the file back to be corrected.')).toHaveFocus();
    expect(await screen.findByText('More information was requested: identity details.')).toBeVisible();
    expect(screen.getByRole('link', { name: 'Edit' })).toBeVisible();
    expect(screen.getByRole('button', { name: 'Submit again' })).toBeVisible();
    expect(screen.getByText(/This is the tier of the earlier submission/)).toBeVisible();
  });

  it('sends one request for two clicks', async () => {
    const { fetchMock } = await openFile(possibleDecisions, {}, new Promise<Response>(() => undefined));
    await choose('Approve');
    await decide();
    await userEvent.dblClick(screen.getByRole('button', { name: 'Yes, approve it' }));

    expect(screen.getByText('Saving the decision…')).toBeVisible();
    expect(fetchMock).toHaveBeenCalledTimes(loads + 1);
  });

  it.each([
    [() => problem(409, { code: 'stale_version' }), /not as it was when you opened it/, true],
    [() => problem(403, { code: 'prepared_by_you' }), /You created, edited or submitted this file/, true],
    [() => problem(409, { code: 'code_of_a_newer_release' }), /You cannot take this decision now/, true],
    [() => problem(400, { code: 'invalid_fields' }), /The reason or the statement does not fit/, true],
    [() => problem(404, { code: 'customer_file_not_found' }), /does not exist any more/, false],
    [() => problem(403, {}), /not allowed to decide/, false],
    [() => problem(500, { title: 'Text from the server' }), /no usable answer/, false],
    [() => problem(401, {}), /session is no longer valid/, false],
  ])('keeps the choice after failure %#', async (answer, message, offersReload) => {
    await openFile(possibleDecisions, {}, answer());
    await choose('Reject');
    await userEvent.selectOptions(screen.getByLabelText('Reason'), 'The risk is too high');
    await decide();
    await userEvent.click(screen.getByRole('button', { name: 'Yes, reject it' }));

    expect((await screen.findByText(message)).closest('[tabindex="-1"]')).toHaveFocus();
    expect(screen.queryByText(/Text from the server|newer_release/)).not.toBeInTheDocument();
    expect(screen.getByLabelText('Reason')).toHaveDisplayValue('The risk is too high');
    expect(screen.queryAllByRole('button', { name: 'Load the current version' })).toHaveLength(offersReload ? 1 : 0);
  });

  it('loads the current file when somebody was faster', async () => {
    await openFile(
      possibleDecisions,
      {},
      problem(409, { code: 'stale_version' }),
      ...after({ status: 'Rejected' }, [{ ...pastDecision, kind: 'Reject', reason: 'RiskTooHigh' }]),
    );
    await choose('Approve');
    await decide();
    await userEvent.click(screen.getByRole('button', { name: 'Yes, approve it' }));
    await userEvent.click(await screen.findByRole('button', { name: 'Load the current version' }));

    expect(await screen.findByText(/This is final\./)).toBeVisible();
    expect(screen.queryByText(/^You (approved|rejected)/)).not.toBeInTheDocument();
  });
});

describe('not deciding', () => {
  it.each([
    ['case_not_finished', /has to be finished first/],
    ['read_only', /can only read/],
    ['prepared_by_you', /You created, edited or submitted/],
    ['worked_by_you', /You worked on a case/],
    ['needs_reviewer', /a reviewer has to decide/],
    ['code_of_a_newer_release', /You cannot take this decision now/],
  ])('says once why: %s', async (code, message) => {
    const { section } = await openFile(refusedDecisions(code));

    expect(section.getByText(message)).toBeVisible();
    expect(section.queryByRole('radio')).not.toBeInTheDocument();
    expect(section.queryByRole('button')).not.toBeInTheDocument();
    expect(screen.queryByText(/newer_release/)).not.toBeInTheDocument();
  });

  it('leaves only the rejection after a sanctions match, and says why', async () => {
    const [approve, , request] = refusedDecisions('sanctions_match');
    const { section } = await openFile([
      approve ?? {},
      { ...possibleDecisions[1], reasons: ['ConfirmedSanctionsMatch'] },
      request ?? {},
    ]);

    expect(section.getByText(/the file can only be rejected/)).toBeVisible();
    expect(section.getAllByRole('radio')).toHaveLength(1);
    await choose('Reject');
    expect(
      within(screen.getByLabelText('Reason'))
        .getAllByRole('option')
        .map(({ textContent }) => textContent),
    ).toEqual(['Choose…', 'Confirmed match on a sanctions list']);
  });

  it('shows a guest what was asked for, without an action', async () => {
    await openFile(refusedDecisions('not_submitted'), {
      file: { ...submittedFile, status: 'InformationRequested' },
      items: [pastDecision, { ...pastDecision, reason: 'Document', decidedAt: '2026-12-22T12:00:00+00:00' }],
      roles: [],
    });

    expect(screen.getByText('More information was requested: identity details.')).toBeVisible();
    expect(screen.getAllByText('Information requested', { selector: 'strong' })).toHaveLength(2);
    expect(screen.queryByRole('link', { name: 'Edit' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Submit again' })).not.toBeInTheDocument();
  });

  it('offers to try again when it cannot be loaded', async () => {
    answers(
      accessOf(),
      Response.json(submittedFile),
      noCase(),
      Response.json(assessment),
      new Response(null, { status: 500 }),
      Response.json({ items: [] }),
      ...decisionAnswers(),
    );
    renderApp(`/customer-files/${fileId}`, signedIn);

    expect(await screen.findByText('The decision could not be loaded.')).toBeVisible();
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByText(/can only read/)).toBeVisible();
  });
});

describe('the queue', () => {
  const page = (...items: object[]) => Response.json({ items, next: null });

  it('shows the tier, the case and the submission, and filters in the address', async () => {
    const fetchMock = answers(
      accessOf(),
      page(waitingFile, { ...waitingFile, id: assessment.run.listId, caseOutcome: null }),
      page(),
    );
    renderApp('/decisions?tier=synthetic', signedIn);

    const [first, second] = await screen.findAllByRole('listitem');
    expect(first).toHaveTextContent(
      /Zyxwina Testperson.*Enhanced tier.*Case: sent to a reviewer.*Submitted 23 Dec 2026/,
    );
    expect(second).toHaveTextContent('No case');
    expect(screen.getByText('2 files shown, the oldest submission first.')).toHaveAttribute('role', 'status');
    expect(screen.getByRole('link', { name: 'Decisions' })).toHaveAttribute('aria-current', 'page');
    expect(screen.getAllByRole('link', { name: 'Zyxwina Testperson' })[0]).toHaveAttribute(
      'href',
      `/customer-files/${fileId}`,
    );

    await userEvent.selectOptions(screen.getByLabelText('Tier'), 'Standard');
    await userEvent.click(screen.getByRole('button', { name: 'Apply' }));
    expect(await screen.findByText('No file with the tier "Standard" waits for a decision.')).toBeVisible();
    expect(fetchMock.mock.calls.slice(1).map(([path]) => path)).toEqual([
      '/api/v1/customer-files/waiting',
      '/api/v1/customer-files/waiting?tier=Standard',
    ]);
  });

  it('says when nothing waits', async () => {
    answers(accessOf(), page());
    renderApp('/decisions', signedIn);

    expect(await screen.findByText('No file waits for a decision.')).toBeVisible();
  });
});
