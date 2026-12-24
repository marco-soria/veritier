import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import {
  accessOf,
  answerReviewOptions,
  answers,
  assessment,
  caseId,
  customerFile,
  decisionAnswers,
  fileId,
  noCase,
  pastDecision,
  refusedDecisions,
  renderApp,
  reviewOptions,
  sentBody,
  settled,
  submittedFile,
} from '../testSupport.tsx';

const signedIn = { state: 'signedIn' } as const;
const problem = (status: number, code: string) => Response.json({ code }, { status });

const reviewFile = {
  id: fileId,
  givenName: 'Zyxwina',
  familyName: 'Testperson',
  tier: 'Standard',
  dueOn: '2026-12-24',
  daysUntilDue: 0,
  startedAt: null as string | null,
  newHitsOnList: null as number | null,
};

describe('the queue', () => {
  const page = (items: object[], nextDueOn: string | null = null, next: string | null = null) =>
    Response.json({ items, next, total: items.length + (next ? 1 : 0), nextDueOn });

  it('says in words when each review is due', async () => {
    const fetchMock = answers(
      accessOf(),
      page([
        { ...reviewFile, dueOn: '2026-01-05', daysUntilDue: -353 },
        { ...reviewFile, id: caseId },
        { ...reviewFile, id: assessment.run.listId, dueOn: '2026-12-25', daysUntilDue: 1 },
        { ...reviewFile, id: crypto.randomUUID(), dueOn: '2027-02-01', startedAt: '2026-12-23T10:00:00+00:00' },
      ]),
    );
    renderApp('/reviews', signedIn);

    const rows = await screen.findAllByRole('listitem');
    expect(rows[0]).toHaveTextContent(/Zyxwina Testperson.*Standard tier.*Overdue since 5 January 2026/);
    expect(rows[1]).toHaveTextContent('Due today');
    expect(rows[2]).toHaveTextContent('Due on 25 December 2026');
    expect(rows[3]).toHaveTextContent(/In review since 23 Dec 2026.*Its date was 1 February 2027/);
    expect(rows[3]).not.toHaveTextContent('Due');
    expect(screen.getByRole('link', { name: 'Reviews' })).toHaveAttribute('aria-current', 'page');
    expect(screen.queryByText(/The next one is due/)).not.toBeInTheDocument();
    expect(screen.getByLabelText('Order')).toHaveDisplayValue('Earliest first');
    expect(fetchMock.mock.lastCall?.[0]).toBe('/api/v1/reviews?order=OldestFirst');
  });

  it('says in words which file has new hits, beside its date', async () => {
    answers(
      accessOf(),
      page([
        { ...reviewFile, daysUntilDue: -3, newHitsOnList: 2 },
        { ...reviewFile, id: caseId },
      ]),
    );
    renderApp('/reviews?status=NewHits', signedIn);

    const rows = await screen.findAllByRole('listitem');
    expect(rows[0]).toHaveTextContent(/Overdue since 24 December 2026.*New hits on list version 2/);
    expect(rows[1]).not.toHaveTextContent('New hits');
    expect(screen.getByLabelText('Status')).toHaveDisplayValue('New hits');
  });

  it('says where a file goes after a review', async () => {
    answers(accessOf(), page([]));
    renderApp('/reviews', signedIn);

    expect(await screen.findByText('There are no approved files and none in review.')).toBeVisible();
    const main = within(screen.getByRole('main'));
    expect(main.getByRole('link', { name: 'Decisions' })).toHaveAttribute('href', '/decisions');
    expect(main.getByRole('link', { name: 'Customer files' })).toHaveAttribute(
      'href',
      '/customer-files?status=InformationRequested',
    );
  });

  it('says when the next one is due, and asks for the next page with the date and the file', async () => {
    const cursor = `2027-03-01_${fileId}`;
    const fetchMock = answers(
      accessOf(),
      page([], '2027-03-01'),
      page([{ ...reviewFile, dueOn: '2027-03-01', daysUntilDue: 67 }], '2027-03-01', cursor),
      Response.json({ items: [{ ...reviewFile, id: caseId }], next: null, total: null, nextDueOn: null }),
    );
    renderApp('/reviews?status=Overdue', signedIn);

    expect(await screen.findByText('No review is due. The next one is due on 1 March 2027.')).toBeVisible();
    expect(screen.getByText(/No files match the status “Due or overdue”/)).toHaveAttribute('role', 'status');

    await userEvent.selectOptions(screen.getByLabelText('Status'), '');
    await userEvent.selectOptions(screen.getByLabelText('Tier'), 'Standard');
    await userEvent.click(screen.getByRole('button', { name: 'Apply' }));
    expect(
      await screen.findByText('No review is due with this search. The next one is due on 1 March 2027.'),
    ).toBeVisible();
    await userEvent.click(screen.getByRole('button', { name: 'Show more' }));

    await screen.findByText(/^2 files shown\./);
    expect(fetchMock.mock.lastCall?.[0]).toBe(`/api/v1/reviews?tier=Standard&order=OldestFirst&after=${cursor}`);
  });

  it.each([fileId, '2027-03-01', `2027-02-31T_${fileId}`, `2027-03-01_${fileId}&x=1`])(
    'refuses an answer with the cursor %s',
    async (next) => {
      answers(accessOf(), page([reviewFile], null, next));
      renderApp('/reviews', signedIn);

      expect(await screen.findByText('The files could not be loaded.')).toBeVisible();
    },
  );
});

const approvedFile = { ...submittedFile, status: 'Approved', version: 5, nextReviewOn: '2027-12-23' };
const approval = { ...pastDecision, kind: 'Approve', reason: null, nextReviewOn: '2027-12-23' };
const current = { reason: 'Due', dueOn: '2026-12-20', startedAt: '2026-12-23T10:00:00+00:00', byYou: false };

/** The requests before anything is done: access, file, assessment, case, options and decisions. */
const loads = 6;

async function openFile(
  options: object[],
  { file = approvedFile, roles = ['Analyst'] }: { file?: object; roles?: string[] } = {},
  ...responses: Parameters<typeof answers>
) {
  answerReviewOptions(...options);
  const fetchMock = answers(
    accessOf(...roles),
    Response.json(file),
    Response.json(assessment),
    noCase(),
    ...decisionAnswers(refusedDecisions('not_submitted'), [approval]),
    ...responses,
  );
  renderApp(`/customer-files/${fileId}`, signedIn);
  await screen.findByText('Decisions on this file, the newest first');
  return fetchMock;
}

const start = () => userEvent.click(screen.getByRole('button', { name: 'Start the review' }));
const confirmation = () => screen.getByRole('group', { name: 'Start this review?' });

describe('starting a review', () => {
  it('takes a reason and two steps, and then the file can be edited and submitted', async () => {
    const fetchMock = await openFile(
      [
        reviewOptions,
        {
          ...reviewOptions,
          refusal: 'not_approved',
          reasons: [],
          current: { ...current, reason: 'RequestedEarly', byYou: true },
        },
      ],
      {},
      Response.json({ ...approvedFile, status: 'InReview', version: 6 }),
      ...decisionAnswers(refusedDecisions('not_submitted'), [approval]),
    );
    expect(await screen.findByText('Due on 23 December 2027.')).toBeVisible();
    expect(screen.queryByRole('link', { name: 'Edit' })).not.toBeInTheDocument();

    await start();
    expect(screen.getByText('Choose a reason first.')).toBeVisible();
    await userEvent.selectOptions(
      screen.getByLabelText('Reason for a review before its date'),
      'The review was asked for early',
    );
    await start();
    expect(confirmation()).toHaveFocus();
    expect(confirmation()).toHaveTextContent('The file goes back to be checked and submitted again.');
    expect(confirmation()).toHaveTextContent('Whoever starts a review cannot decide on this file later.');
    expect(confirmation()).toHaveTextContent('A review cannot be cancelled.');
    expect(confirmation()).not.toHaveTextContent('You are a reviewer');
    await settled();
    expect(fetchMock).toHaveBeenCalledTimes(loads);
    await userEvent.click(screen.getByRole('button', { name: 'Yes, start it' }));

    const notice = await screen.findByText('You started the review. Check the file, and submit it again.');
    await waitFor(() => {
      expect(notice).toHaveFocus();
    });
    expect(fetchMock.mock.calls[loads]?.[0]).toBe(`/api/v1/customer-files/${fileId}/reviews`);
    expect(sentBody(fetchMock, loads)).toEqual({ version: 5, reason: 'RequestedEarly' });
    const message = await screen.findByText('This file is in review: the review was asked for early.');
    const edit = screen.getByRole('link', { name: 'Edit' });
    expect(message.compareDocumentPosition(edit) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
    expect(screen.getByText(/^Started/)).toHaveTextContent(/by you\. The date of the review was 20 December 2026\./);
    expect(screen.getByRole('button', { name: 'Submit again' })).toBeVisible();
    expect(screen.getByText(/This is the tier of the earlier approval/)).toBeVisible();
    expect(screen.getByText('Next review, from the earlier approval')).toBeVisible();
    expect(screen.queryByRole('button', { name: 'Start the review' })).not.toBeInTheDocument();
  });

  it.each([
    [-3, 'Overdue since 23 December 2027.'],
    [0, 'Due today.'],
  ])('that is due by %i days has one reason, which is not asked for', async (daysUntilDue, words) => {
    const fetchMock = await openFile(
      [{ ...reviewOptions, reasons: ['Due'], daysUntilDue }],
      {},
      problem(409, 'stale_version'),
    );
    expect(await screen.findByText(words)).toBeVisible();
    expect(screen.queryByLabelText('Reason for a review before its date')).not.toBeInTheDocument();

    await start();
    expect(confirmation()).toHaveTextContent('Reason: the review is due.');
    await userEvent.click(screen.getByRole('button', { name: 'Yes, start it' }));

    expect(await screen.findByText(/The file is not as it was when you opened it\./)).toBeVisible();
    expect(sentBody(fetchMock, loads)).toEqual({ version: 5, reason: 'Due' });
  });

  it.each([
    [false, 'You are a reviewer: if the new submission needs a reviewer, another reviewer has to decide.'],
    [
      true,
      'You are a reviewer: the tier is Enhanced or a politically exposed person was confirmed, so another reviewer has to decide.',
    ],
  ])('tells a reviewer who has to decide (%s)', async (leavesItToAnotherReviewer, words) => {
    await openFile([{ ...reviewOptions, reasons: ['Due'], leavesItToAnotherReviewer }], { roles: ['Reviewer'] });
    await screen.findByRole('button', { name: 'Start the review' });

    await start();

    expect(within(confirmation()).getByText(words)).toBeVisible();
    expect(confirmation()).toHaveTextContent('A review cannot be cancelled.');
  });

  it.each([
    [
      problem(400, 'invalid_fields'),
      /its reason is not possible any more\. Its date came, or the file was compared/,
      true,
    ],
    [problem(409, 'not_approved'), /the file is not approved any more/, true],
    [problem(404, 'customer_file_not_found'), /the file does not exist any more/, false],
    [new Response(null, { status: 403 }), /Your account is not allowed to start one/, false],
    [new Response(null, { status: 500 }), /the review may not be started/, false],
  ])('that was not saved says why (%#)', async (answer, words, offersReload) => {
    await openFile([{ ...reviewOptions, reasons: ['Due'] }], {}, answer);
    await screen.findByRole('button', { name: 'Start the review' });
    await start();
    await userEvent.click(screen.getByRole('button', { name: 'Yes, start it' }));

    expect(await screen.findByText(words)).toBeVisible();
    expect(screen.queryAllByRole('button', { name: 'Load the current version' })).toHaveLength(offersReload ? 1 : 0);
  });

  it('is not offered to a guest', async () => {
    await openFile([{ ...reviewOptions, refusal: 'read_only', reasons: [] }], { roles: [] });

    expect(await screen.findByText('Due on 23 December 2027.')).toBeVisible();
    expect(screen.getByText('Your account can only read. An analyst or a reviewer starts the review.')).toBeVisible();
    expect(screen.queryByRole('button', { name: 'Start the review' })).not.toBeInTheDocument();
  });
});

describe('an approved file and the lists after its approval', () => {
  const hit = (assessment.run.hits as object[])[0];
  const newest = { listId: assessment.run.listId, listNumber: 2, comparedAt: '2026-12-24T10:00:00+00:00' };

  it('shows each new hit with what is new, and the only reason', async () => {
    const newHits = [
      { ...hit, reference: 'PEP-0081', novelty: 'NewEntry' },
      { ...hit, reference: 'SAN-0019', novelty: 'ChangedEntry' },
    ];
    await openFile([
      {
        ...reviewOptions,
        reasons: ['NewScreeningList'],
        comparison: { notComparedWith: null, newest: { ...newest, newHits } },
      },
    ]);

    const section = (await screen.findByRole('heading', { name: 'New hits on list version 2' })).closest('section');
    const rows = within(section ?? document.body).getAllByRole('listitem');
    expect(rows[0]).toHaveTextContent(/PEP-0081.*score.*New entry: it was not on the list of the approval\./);
    expect(rows[1]).toHaveTextContent(/SAN-0019.*Changed entry: it is not as it was on the list of the approval\./);
    expect(screen.getByText(/there are new hits since the approval, so the file needs a review\./)).toBeVisible();
    expect(screen.queryByLabelText('Reason for a review before its date')).not.toBeInTheDocument();
    await start();
    expect(confirmation()).toHaveTextContent('Reason: there is a new screening list.');
  });

  it('says when it was compared without news, and that a newer list waits', async () => {
    await openFile([{ ...reviewOptions, comparison: { notComparedWith: 3, newest: { ...newest, newHits: [] } } }]);

    expect(await screen.findByText(/no new hits since the approval\./)).toHaveTextContent(
      /^Compared 24 Dec 2026.* with screening list version 2: no new hits/,
    );
    expect(screen.getByText(/not compared yet with the active screening list, version 3\./)).toBeVisible();
    expect(screen.queryByRole('heading', { name: /New hits/ })).not.toBeInTheDocument();
  });

  it('says nothing when no list is newer than the approval', async () => {
    await openFile([reviewOptions]);

    await screen.findByRole('button', { name: 'Start the review' });
    expect(screen.queryByText(/^Compared .* since the approval|not compared yet/)).not.toBeInTheDocument();
  });
});

it('a guest reads why a file is in review, without its actions', async () => {
  await openFile([{ ...reviewOptions, refusal: 'not_approved', reasons: [], current }], {
    file: { ...approvedFile, status: 'InReview' },
    roles: [],
  });

  expect(await screen.findByText('This file is in review: the review is due.')).toBeVisible();
  expect(screen.getByText(/^Started/)).toHaveTextContent('by somebody else');
  expect(screen.queryByRole('link', { name: 'Edit' })).not.toBeInTheDocument();
});

it('a draft asks for no review', async () => {
  answers(accessOf(), Response.json(customerFile));
  renderApp(`/customer-files/${fileId}`, signedIn);

  await screen.findByText('Draft');
  await settled();
  const file = `/api/v1/customer-files/${fileId}`;
  expect(vi.mocked(fetch).mock.calls.map(([path]) => path)).toEqual(['/api/v1/me', file, `${file}/timeline`]);
  expect(screen.queryByRole('heading', { name: 'Next review' })).not.toBeInTheDocument();
});
