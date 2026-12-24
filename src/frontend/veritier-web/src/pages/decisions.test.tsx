import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import {
  accessOf,
  answers,
  answersWithHistory,
  assessment,
  auditEntry,
  decisionAnswers,
  fileId,
  listPage,
  noCase,
  pastDecision,
  possibleDecisions,
  refusedDecisions,
  renderApp,
  reviewCase,
  reviewCaseItem,
  sentBody,
  settled,
  startedCase,
  submittedFile,
  waitingFile,
} from '../testSupport.tsx';

const signedIn = { state: 'signedIn' } as const;
const problem = (status: number, body: object) => Response.json(body, { status });

/** The requests before a decision: access, file, assessment, case, options and decisions. The history is not counted. */
const loads = 6;

async function openFile(
  options: object[],
  {
    file = submittedFile,
    items = [],
    roles = ['Reviewer'],
    cases: [caseItem, ...caseDetail] = [],
  }: { file?: object; items?: object[]; roles?: string[]; cases?: Response[] } = {},
  ...responses: Parameters<typeof answers>
) {
  const fetchMock = answers(
    accessOf(...roles),
    Response.json(file),
    Response.json(assessment),
    caseItem ?? noCase(),
    ...decisionAnswers(options, items),
    ...caseDetail,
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

/** The answers for a finished case with these findings. */
const finishedCase = (...findings: [reference: string, kind: string, finding: string, reason?: string][]) => [
  Response.json({ ...reviewCaseItem, status: 'Escalated' }),
  Response.json({
    ...startedCase,
    status: 'Escalated',
    finishedAt: '2026-12-23T12:00:00+00:00',
    hits: findings.map(([reference, kind, finding, reason = null]) => ({
      ...reviewCase.hits[0],
      reference,
      kind,
      finding,
      reason,
    })),
  }),
];

const expectBefore = (one: Element, other: Element) => {
  expect(one.compareDocumentPosition(other) & Node.DOCUMENT_POSITION_FOLLOWING).toBeTruthy();
};
const choose = (name: string) => userEvent.click(screen.getByRole('radio', { name }));
const decide = () => userEvent.click(screen.getByRole('button', { name: 'Decide' }));
const changedFile = (change: object) => Response.json({ ...submittedFile, version: 5, ...change });
/** The case and the assessment are not asked for again. */
const after = (change: object, items: object[]) => [
  changedFile(change),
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
    await settled();
    expect(fetchMock).toHaveBeenCalledTimes(loads);
    await userEvent.click(screen.getByRole('button', { name: 'Yes, approve it' }));

    expect(await screen.findByText('You approved the file.')).toHaveFocus();
    expect(sentBody(fetchMock, loads)).toEqual({ version: 4, kind: 'Approve' });
    expect(await screen.findByText(/Due on 23 December 2027/)).toBeVisible();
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
    await settled();
    expect(fetchMock).toHaveBeenCalledTimes(loads);
  });

  it('names one entry in the statement', async () => {
    await openFile([{ ...possibleDecisions[0], needsStatement: true }], {
      cases: finishedCase(['PEP-0004', 'Pep', 'Unclear'], ['SAN-0001', 'Sanctions', 'FalsePositive', 'DifferentName']),
    });
    await choose('Approve');

    expect(
      screen.getByRole('checkbox', { name: 'I state that PEP-0004, marked as unclear, is another person.' }),
    ).toBeVisible();
  });

  it('needs the statement when the api asks for it', async () => {
    const [approve, ...others] = possibleDecisions;
    const { fetchMock } = await openFile(
      [{ ...approve, needsStatement: true }, ...others],
      { cases: finishedCase(['PEP-0004', 'Pep', 'Unclear'], ['PEP-0067', 'Pep', 'Unclear']) },
      ...after({ status: 'Approved' }, [{ ...pastDecision, kind: 'Approve', reason: null, statement: true }]),
    );
    await choose('Approve');
    await decide();
    expect(await screen.findByText('Confirm the statement about the unclear hits first.')).toBeVisible();
    await userEvent.click(
      screen.getByRole('checkbox', {
        name: 'I state that PEP-0004 and PEP-0067, marked as unclear, are other people.',
      }),
    );
    await decide();
    await userEvent.click(screen.getByRole('button', { name: 'Yes, approve it' }));

    expect(await screen.findByText(/^With the statement that the unclear hits/)).toBeVisible();
    // One request more: the case itself.
    expect(sentBody(fetchMock, loads + 1)).toEqual({ version: 4, kind: 'Approve', statement: true });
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
    const message = await screen.findByText('More information was requested: identity details.');
    expectBefore(message, screen.getByRole('link', { name: 'Edit' }));
    expectBefore(message, screen.getByRole('button', { name: 'Submit again' }));
    expect(screen.getByText(/This is the tier of the earlier submission/)).toBeVisible();
  });

  it('sends one request for two clicks', async () => {
    const { fetchMock } = await openFile(possibleDecisions, {}, new Promise<Response>(() => undefined));
    await choose('Approve');
    await decide();
    await userEvent.dblClick(screen.getByRole('button', { name: 'Yes, approve it' }));

    expect(screen.getByText('Saving the decision…')).toBeVisible();
    await settled();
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
      changedFile({ status: 'Rejected' }),
      Response.json(assessment),
      noCase(),
      ...decisionAnswers(refusedDecisions('not_submitted'), [
        { ...pastDecision, kind: 'Reject', reason: 'RiskTooHigh' },
      ]),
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
    const { section } = await openFile(refusedDecisions('not_submitted'), {
      file: { ...submittedFile, status: 'InformationRequested' },
      items: [pastDecision, { ...pastDecision, reason: 'Document', decidedAt: '2026-12-22T12:00:00+00:00' }],
      roles: [],
    });

    // Once, at the top. The section only has the list.
    const message = screen.getByText('More information was requested: identity details.');
    expectBefore(message, screen.getByRole('heading', { name: 'Review case' }));
    expect(section.queryByText(/^More information/)).not.toBeInTheDocument();
    expect(section.getAllByText('Information requested', { selector: 'strong' })).toHaveLength(2);
    expect(screen.queryByRole('link', { name: 'Edit' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Submit again' })).not.toBeInTheDocument();
  });

  it('offers to try again when it cannot be loaded', async () => {
    answers(
      accessOf(),
      Response.json(submittedFile),
      Response.json(assessment),
      noCase(),
      new Response(null, { status: 500 }),
      Response.json({ items: [] }),
      noCase(),
      ...decisionAnswers(),
    );
    renderApp(`/customer-files/${fileId}`, signedIn);

    expect(await screen.findByText('The decision could not be loaded.')).toBeVisible();
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByText(/can only read/)).toBeVisible();
  });
});

describe('what the case found', () => {
  it('is a list for everybody, with what needs attention first', async () => {
    const { section } = await openFile(refusedDecisions('read_only'), {
      roles: [],
      cases: finishedCase(
        ['PEP-0001', 'Pep', 'FalsePositive', 'DifferentDateOfBirth'],
        ['SAN-0002', 'Sanctions', 'ConfirmedMatch'],
        ['PEP-0003', 'Pep', 'Unclear'],
      ),
    });

    expect(section.getAllByRole('listitem').map((item) => item.textContent)).toEqual([
      'PEP-0003, politically exposed person: Unclear.',
      'SAN-0002, sanctions: The same person (confirmed match).',
      'PEP-0001, politically exposed person: Another person (false positive), because of a different date of birth.',
    ]);
    expectBefore(section.getByText('What the case found'), section.getByText(/can only read/));
  });

  it('is above the form', async () => {
    const { section } = await openFile(possibleDecisions, { cases: finishedCase(['PEP-0003', 'Pep', 'Unclear']) });

    expectBefore(section.getByRole('listitem'), section.getByRole('form', { name: 'Decision' }));
  });

  it('is said when the case had no hits', async () => {
    const { section } = await openFile(possibleDecisions, { cases: finishedCase() });

    expect(section.getByText(/It had no hits/)).toBeVisible();
    expect(section.queryByRole('list')).not.toBeInTheDocument();
  });

  it.each([
    ['without a case', () => [noCase()]],
    ['with an open case', () => [Response.json(reviewCaseItem)]],
  ])('is not there for a file %s', async (_, cases) => {
    const { section } = await openFile(refusedDecisions('read_only'), { cases: cases() });

    expect(section.queryByText(/What the case found|no hits/)).not.toBeInTheDocument();
    expect(section.queryByRole('list')).not.toBeInTheDocument();
  });

  it('has to be loaded before anybody decides', async () => {
    const { section } = await openFile(possibleDecisions, {
      cases: [Response.json({ ...reviewCaseItem, status: 'Escalated' }), new Response(null, { status: 500 })],
    });

    expect(section.getByText('The decision could not be loaded.')).toBeVisible();
    expect(section.queryByRole('radio')).not.toBeInTheDocument();
    // The state of the case is known.
    expect(screen.getByRole('link', { name: 'Open the case page' })).toBeVisible();
  });
});

it('nobody decides beside a case that was finished meanwhile, until its findings are there', async () => {
  const [item, detail] = finishedCase(['PEP-0004', 'Pep', 'Unclear']);
  answers(
    accessOf('Reviewer'),
    Response.json(submittedFile),
    Response.json(assessment),
    Response.json(reviewCaseItem),
    ...decisionAnswers(possibleDecisions),
    item ?? noCase(),
    ...decisionAnswers(possibleDecisions),
    detail ?? noCase(),
  );
  renderApp(`/customer-files/${fileId}`, signedIn);

  expect(await screen.findByText('The decision could not be loaded.')).toBeVisible();
  expect(screen.queryByRole('radio')).not.toBeInTheDocument();
  await userEvent.click(screen.getByRole('button', { name: 'Try again' }));

  expect(await screen.findByText('What the case found')).toBeVisible();
  expect(screen.getByRole('radio', { name: 'Approve' })).toBeVisible();
});

describe('the requests of a customer file', () => {
  const file = `/api/v1/customer-files/${fileId}`;

  it('are each made once, and after a decision only for what it changed', async () => {
    const entry = { ...auditEntry, hash: null, action: 'CustomerFileSubmitted' };
    const finished = finishedCase(['PEP-0004', 'Pep', 'FalsePositive', 'DifferentName']);
    const fetchMock = answersWithHistory(
      [
        Response.json({ items: [entry], next: null }),
        Response.json({
          items: [entry, { ...entry, sequence: 9, action: 'CustomerFileApproved', by: 'You' }],
          next: null,
        }),
      ],
      accessOf('Reviewer'),
      Response.json(submittedFile),
      Response.json(assessment),
      ...finished.slice(0, 1),
      ...decisionAnswers(possibleDecisions),
      ...finished.slice(1),
      ...after({ status: 'Approved' }, [{ ...pastDecision, kind: 'Approve', reason: null, byYou: true }]),
    );
    const paths = () => fetchMock.mock.calls.map(([path]) => path);
    renderApp(`/customer-files/${fileId}`, signedIn);
    await screen.findByText('What the case found');

    const atFirst = [
      '/api/v1/me',
      file,
      `${file}/assessment`,
      `${file}/case`,
      `${file}/decision-options`,
      `${file}/decisions`,
      `/api/v1/cases/${reviewCaseItem.id}`,
    ];
    await settled();
    expect(paths()).toEqual(atFirst);
    // Found again each time: it is another one after the decision.
    const history = () => {
      const section = screen.getByRole('heading', { name: 'History' }).closest('section');
      return within(section ?? document.createElement('section')).queryAllByRole('listitem');
    };
    await vi.waitFor(() => {
      expect(history()).toHaveLength(1);
    });

    await choose('Approve');
    await decide();
    await userEvent.click(screen.getByRole('button', { name: 'Yes, approve it' }));

    await vi.waitFor(() => {
      expect(history()).toHaveLength(2);
    });
    expect(history()[1]).toHaveTextContent(/^Approved by you/);
    expect(await screen.findByText('Decisions on this file, the newest first')).toBeVisible();
    expect(screen.getByRole('table', { name: 'Points by factor' })).toBeVisible();
    expect(screen.getByRole('link', { name: 'Open the case page' })).toBeVisible();
    await settled();
    expect(paths().slice(atFirst.length)).toEqual([
      `${file}/decisions`,
      `${file}/decision-options`,
      `${file}/decisions`,
    ]);
  });
});

describe('the queue', () => {
  const page = (...items: object[]) => listPage(items);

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
    expect(screen.getByText('2 files shown.')).toHaveAttribute('role', 'status');
    expect(screen.getByRole('link', { name: 'Decisions' })).toHaveAttribute('aria-current', 'page');
    expect(screen.getAllByRole('link', { name: 'Zyxwina Testperson' })[0]).toHaveAttribute(
      'href',
      `/customer-files/${fileId}`,
    );

    await userEvent.selectOptions(screen.getByLabelText('Tier'), 'Standard');
    await userEvent.click(screen.getByRole('button', { name: 'Apply' }));
    expect(
      await screen.findByText(
        'No files match the status “Waiting for a decision” and the tier “Standard”. Clear the search to start again.',
      ),
    ).toBeVisible();
    expect(fetchMock.mock.calls.slice(1).map(([path]) => path)).toEqual([
      '/api/v1/decisions?state=Waiting&order=OldestFirst',
      '/api/v1/decisions?state=Waiting&tier=Standard&order=OldestFirst',
    ]);
  });

  it('shows decided files with their decision, the newest first, without the filter of the waiting ones', async () => {
    const approval = { ...pastDecision, kind: 'Approve', reason: null, byYou: true, nextReviewOn: '2027-12-23' };
    const fetchMock = answers(
      accessOf(),
      page(waitingFile),
      page(
        { ...waitingFile, decision: approval },
        { ...waitingFile, id: assessment.run.listId, decision: pastDecision },
      ),
    );
    renderApp('/decisions?ending=Escalated', signedIn);
    await screen.findByText('1 file shown.');
    expect(screen.getByLabelText('Order')).toHaveDisplayValue('Oldest first');

    await userEvent.selectOptions(screen.getByLabelText('Status'), 'Approved');
    await userEvent.click(screen.getByRole('button', { name: 'Apply' }));

    await screen.findByText('2 files shown.');
    const [first, second] = screen.getAllByRole('listitem');
    expect(first).toHaveTextContent(/Approved.*Next review on 23 December 2027.*Decided 23 Dec 2026.*by you/);
    expect(second).toHaveTextContent(/Information requested: identity details.*by somebody else/);
    expect(screen.queryByLabelText('Case')).not.toBeInTheDocument();
    expect(screen.getByLabelText('Order')).toHaveDisplayValue('Newest first');
    expect(fetchMock.mock.lastCall?.[0]).toBe('/api/v1/decisions?state=Approved&order=NewestFirst');
  });

  it('says when nothing waits', async () => {
    answers(accessOf(), page());
    renderApp('/decisions', signedIn);

    expect(await screen.findByText('No file waits for a decision.')).toBeVisible();
  });
});
