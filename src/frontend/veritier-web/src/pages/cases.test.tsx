import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import {
  accessOf,
  answers,
  assessment,
  caseId,
  fileId,
  listPage,
  renderApp,
  reviewCase,
  reviewCaseItem,
  sentBody,
  settled,
  startedCase,
} from '../testSupport.tsx';

const signedIn = { state: 'signedIn' } as const;
const page = (...items: object[]) => listPage(items);
const problem = (status: number, body: object) => Response.json(body, { status });

async function openCase(body: object, roles: string[], ...responses: Parameters<typeof answers>) {
  const fetchMock = answers(accessOf(...roles), Response.json(body), Response.json(assessment), ...responses);
  const app = renderApp(`/cases/${caseId}`, signedIn);
  await screen.findByRole('table', { name: 'Points by factor' });
  return { fetchMock, ...app };
}

describe('the queue', () => {
  const pathsOf = (fetchMock: ReturnType<typeof answers>) => fetchMock.mock.calls.slice(1).map(([path]) => path);

  it('starts with the open cases and says why each one is there', async () => {
    const fetchMock = answers(
      accessOf(),
      page(reviewCaseItem, { ...reviewCaseItem, id: fileId, strongHits: 1, weakHits: 0 }),
    );
    renderApp('/cases', signedIn);

    const [first, second] = await screen.findAllByRole('listitem');
    expect(first).toHaveTextContent(
      /Zyxwina Testperson.*Open.*File: submitted.*2 weak hits.*Standard tier.*Opened 23 Dec 2026/,
    );
    expect(second).toHaveTextContent('1 strong hit');
    expect(screen.getByRole('link', { name: 'Cases' })).toHaveAttribute('aria-current', 'page');
    expect(within(screen.getByRole('main')).getAllByRole('link')[0]).toHaveAttribute('href', `/cases/${caseId}`);
    expect(screen.getByText('2 cases shown.')).toHaveAttribute('role', 'status');
    expect(screen.getByLabelText('Status')).toHaveDisplayValue('Open');
    expect(pathsOf(fetchMock)).toEqual(['/api/v1/cases?status=Open&order=OldestFirst']);
  });

  it('filters on request, and says when there is nothing', async () => {
    const fetchMock = answers(accessOf(), page(), page(), page(), page());
    renderApp('/cases', signedIn);
    expect(await screen.findByText('There are no open cases.')).toBeVisible();

    const apply = async (label: string) => {
      await userEvent.selectOptions(screen.getByLabelText('Status'), label);
      await userEvent.click(screen.getByRole('button', { name: 'Apply' }));
    };
    await apply('Sent to a reviewer');
    expect(
      await screen.findByText('No cases match the status “Sent to a reviewer”. Clear the search to start again.'),
    ).toBeVisible();
    await apply('All');
    expect(await screen.findByText('No cases match this search. Clear the search to start again.')).toBeVisible();
    await apply('Open');
    await screen.findByText('There are no open cases.');

    expect(pathsOf(fetchMock)).toEqual([
      '/api/v1/cases?status=Open&order=OldestFirst',
      '/api/v1/cases?status=Escalated&order=OldestFirst',
      '/api/v1/cases?order=OldestFirst',
      '/api/v1/cases?status=Open&order=OldestFirst',
    ]);
  });

  it.each([
    ['?status=All', '/api/v1/cases?order=OldestFirst', 'All'],
    ['?status=InProgress', '/api/v1/cases?status=InProgress&order=OldestFirst', 'In progress'],
    ['?status=synthetic', '/api/v1/cases?status=Open&order=OldestFirst', 'Open'],
  ])('reads the address %s', async (query, path, label) => {
    const fetchMock = answers(accessOf(), page(reviewCaseItem));
    renderApp(`/cases${query}`, signedIn);

    await screen.findByText('1 case shown.');
    expect(pathsOf(fetchMock)).toEqual([path]);
    expect(screen.getByLabelText('Status')).toHaveDisplayValue(label);
  });

  it('takes the tier and the hits, in the address too', async () => {
    const fetchMock = answers(accessOf(), page(reviewCaseItem), page());
    renderApp('/cases?tier=Standard&hits=OnlyWeak', signedIn);
    await screen.findByText('1 case shown.');

    await userEvent.selectOptions(screen.getByLabelText('Hits'), 'No hits');
    await userEvent.click(screen.getByRole('button', { name: 'Apply' }));

    const empty = 'No cases match the status “Open”, the tier “Standard”, and the hits “No hits”.';
    expect(await screen.findByText(empty, { exact: false })).toBeVisible();
    expect(pathsOf(fetchMock)).toEqual([
      '/api/v1/cases?status=Open&tier=Standard&hits=OnlyWeak&order=OldestFirst',
      '/api/v1/cases?status=Open&tier=Standard&hits=None&order=OldestFirst',
    ]);
  });

  it('offers only states that this release writes', async () => {
    answers(accessOf(), page());
    renderApp('/cases', signedIn);
    await screen.findByText(/^There are no open cases/);

    const options = within(screen.getByLabelText('Status')).getAllByRole('option');
    expect(options.map((option) => option.textContent)).toEqual([
      'All',
      'Open',
      'In progress',
      'Dismissed',
      'Sent to a reviewer',
    ]);
  });
});

describe('the case', () => {
  it('compares the customer with each entry in words', async () => {
    const { fetchMock } = await openCase(reviewCase, []);

    expect(screen.getByRole('heading', { level: 1, name: 'Case of Zyxwina Testperson' })).toBeVisible();
    expect(document.title).toBe('Case · VeriTier');
    expect(screen.getByText('2 weak hits on the screening list.')).toBeVisible();
    expect(screen.getByText('Standard, 25 points')).toBeVisible();
    const first = within(screen.getByRole('table', { name: 'The customer and SAN-0001' }));
    expect(first.getByRole('row', { name: /^Name\s*Score 0\.9556 Zyxwina Testperson Zorvan Quillmar$/ })).toBeVisible();
    expect(first.getByRole('row', { name: /^Date of birth\s*Different 3 February 1990 6 May 1960$/ })).toBeVisible();
    expect(first.getByRole('row', { name: /^Nationality\s*Same Peru Chile, Peru$/ })).toBeVisible();
    const second = within(screen.getByRole('table', { name: 'The customer and PEP-0002' }));
    expect(second.getByRole('row', { name: /Zorvan Bestrane\s*Another name of the entry$/ })).toBeVisible();
    expect(second.getByRole('row', { name: /^Date of birth\s*Cannot be compared .* Not on the list$/ })).toBeVisible();
    expect(second.getByRole('row', { name: /^Nationality\s*Cannot be compared Peru Not on the list$/ })).toBeVisible();
    // The page shows the hits itself, so the explanation does not repeat them.
    expect(screen.queryByText(/Main name of/)).not.toBeInTheDocument();
    expect(fetchMock.mock.lastCall?.[0]).toBe(`/api/v1/customer-files/${fileId}/assessment`);
  });

  it.each([[[]], [['Admin']]])('has no action for %j', async (roles) => {
    await openCase(startedCase, roles);

    expect(screen.queryByRole('button', { name: /case/ })).not.toBeInTheDocument();
    expect(screen.queryByRole('radio')).not.toBeInTheDocument();
    expect(screen.getByText('In progress')).toBeVisible();
  });

  it('shows the findings of a finished case, and who finished it', async () => {
    const [first, second] = reviewCase.hits;
    await openCase(
      {
        ...startedCase,
        status: 'Escalated',
        startedByYou: false,
        finishedAt: '2026-12-23T12:00:00+00:00',
        finishedByYou: true,
        hits: [
          { ...first, finding: 'FalsePositive', reason: 'DifferentDateOfBirth' },
          { ...second, finding: 'Unclear' },
        ],
      },
      ['Analyst'],
    );

    expect(screen.getByText('Sent to a reviewer')).toBeVisible();
    expect(screen.getByText(/^Started/)).toHaveTextContent(/by somebody else$/);
    expect(screen.getByText(/^Finished/)).toHaveTextContent(/by you$/);
    const findings = screen.getAllByText(/^Finding:/).map((item) => item.textContent);
    expect(findings).toEqual([
      'Finding: Another person (false positive), because of a different date of birth.',
      'Finding: Unclear.',
    ]);
    expect(screen.queryByRole('radio')).not.toBeInTheDocument();
  });

  it.each([
    [
      'of a file that waits for information',
      { fileStatus: 'InformationRequested' },
      /^More information was requested/,
      3,
    ],
    ['of a file in review', { fileStatus: 'InReview' }, /^The file is in review/, 3],
    ['of a closed file', { fileStatus: 'Closed' }, /^The file is closed/, 3],
    ['of an earlier submission', { isEarlierSubmission: true }, /^This case belongs to an earlier submission/, 2],
  ])('%s has the results without the customer', async (_, change, why, requests) => {
    const [first, second] = reviewCase.hits;
    const fetchMock = answers(
      accessOf('Analyst'),
      Response.json({
        ...startedCase,
        status: 'Escalated',
        finishedAt: '2026-12-23T12:00:00+00:00',
        customer: null,
        ...change,
        hits: [
          { ...first, finding: 'FalsePositive', reason: 'DifferentDateOfBirth' },
          { ...second, finding: 'Unclear' },
        ],
      }),
      Response.json(assessment),
    );
    renderApp(`/cases/${caseId}`, signedIn);

    expect(await screen.findByText(why)).toBeVisible();
    expect(screen.getByRole('heading', { level: 1, name: 'Case' })).toBeVisible();
    expect(screen.getByRole('link', { name: 'Open the file with its current values' })).toHaveAttribute(
      'href',
      `/customer-files/${fileId}`,
    );
    const table = within(screen.getByRole('table', { name: 'The customer and SAN-0001' }));
    expect(table.getAllByRole('columnheader').map((cell) => cell.textContent)).toEqual(['Value', 'List entry']);
    expect(table.getByRole('row', { name: /^Name\s*Score 0\.9556 Zorvan Quillmar$/ })).toBeVisible();
    expect(table.getByRole('row', { name: /^Date of birth\s*Different 6 May 1960$/ })).toBeVisible();
    expect(table.getByRole('row', { name: /^Nationality\s*Same Chile, Peru$/ })).toBeVisible();
    expect(screen.getAllByText('Cannot be compared')).toHaveLength(2);
    expect(screen.getAllByText(/^Finding:/)).toHaveLength(2);
    expect(screen.getByText('Standard, 25 points')).toBeVisible();
    // The api explains the newest assessment, which is not the one of an earlier case.
    if (requests === 3) {
      expect(await screen.findByRole('table', { name: 'Points by factor' })).toBeVisible();
    }
    await settled();
    expect(fetchMock).toHaveBeenCalledTimes(requests);
  });

  it.each([
    [{ fileStatus: 'Submitted' }, /submitted\. The decision is on its page\.$/],
    [{ fileStatus: 'Approved' }, /approved\.$/],
    [{ fileStatus: 'Submitted', finishedAt: null }, /submitted\.$/],
  ])('leads to the file with its state: %j', async (change, text) => {
    await openCase({ ...startedCase, status: 'Dismissed', finishedAt: '2026-12-23T12:00:00+00:00', ...change }, []);

    expect(screen.getByRole('link', { name: 'Customer file' }).parentElement).toHaveTextContent(text);
  });

  it('says that there is no such case', async () => {
    answers(accessOf(), problem(404, { code: 'case_not_found' }));
    renderApp(`/cases/${caseId}`, signedIn);

    expect(await screen.findByRole('heading', { name: 'Case not found' })).toBeVisible();
  });
});

describe('starting', () => {
  it('warns first, and then asks what each hit is', async () => {
    const { fetchMock } = await openCase(
      reviewCase,
      ['Analyst'],
      Response.json({ id: caseId, status: 'InProgress', version: 2, outcome: null }),
      Response.json(startedCase),
      Response.json(assessment),
    );
    await userEvent.click(screen.getByRole('button', { name: 'Start the case' }));

    const question = screen.getByRole('group', { name: 'Start this case?' });
    expect(question).toHaveFocus();
    expect(question).toHaveTextContent('Whoever works on a case cannot decide on it later.');
    expect(question).not.toHaveTextContent('You are a reviewer');
    await settled();
    expect(fetchMock).toHaveBeenCalledTimes(3);
    await userEvent.click(screen.getByRole('button', { name: 'Yes, start it' }));

    expect(await screen.findByText(/^You started the case/)).toHaveFocus();
    expect(sentBody(fetchMock, 3)).toEqual({ version: 1 });
    expect(await screen.findByRole('radiogroup', { name: 'What is SAN-0001?' })).toBeVisible();
  });

  it('tells a reviewer that another one has to decide', async () => {
    await openCase(reviewCase, ['Reviewer']);
    await userEvent.click(screen.getByRole('button', { name: 'Start the case' }));

    expect(screen.getByText(/another reviewer has to decide/)).toBeVisible();
  });

  it('loads the current case when somebody was faster', async () => {
    await openCase(
      reviewCase,
      ['Analyst'],
      problem(409, { code: 'stale_version' }),
      Response.json({ ...startedCase, startedByYou: false }),
      Response.json(assessment),
    );
    await userEvent.click(screen.getByRole('button', { name: 'Start the case' }));
    await userEvent.click(screen.getByRole('button', { name: 'Yes, start it' }));
    await userEvent.click(await screen.findByRole('button', { name: 'Load the current case' }));

    expect(await screen.findByText('In progress')).toBeVisible();
    expect(screen.queryByText(/^You started/)).not.toBeInTheDocument();
  });
});

describe('finishing', () => {
  const choose = async (reference: string, finding: RegExp, reason?: string) => {
    const group = within(screen.getByRole('radiogroup', { name: `What is ${reference}?` }));
    await userEvent.click(group.getByRole('radio', { name: finding }));
    if (reason) {
      await userEvent.selectOptions(screen.getByLabelText(`Why is ${reference} another person?`), reason);
    }
  };
  const finish = () => userEvent.click(screen.getByRole('button', { name: 'Finish the case' }));
  const reasonsOf = (reference: string) =>
    within(screen.getByLabelText(`Why is ${reference} another person?`))
      .getAllByRole('option')
      .map((option) => option.textContent);

  it('dismisses when every hit is another person', async () => {
    const { fetchMock } = await openCase(
      startedCase,
      ['Analyst'],
      Response.json({ id: caseId, status: 'Dismissed', version: 3, outcome: 'Dismissed' }),
      Response.json({ ...startedCase, status: 'Dismissed', version: 3 }),
      Response.json(assessment),
    );
    await choose('SAN-0001', /false positive/, 'Different date of birth');
    await choose('PEP-0002', /false positive/, 'Different name');
    await finish();

    const question = screen.getByRole('group', { name: 'Finish this case?' });
    expect(question).toHaveFocus();
    expect(question).toHaveTextContent('The case will be dismissed.');
    expect(question).toHaveTextContent('This cannot be undone');
    for (const radio of screen.getAllByRole('radio')) {
      expect(radio).toBeDisabled();
    }
    await userEvent.click(screen.getByRole('button', { name: 'Yes, dismiss it' }));

    expect(await screen.findByText('The case was dismissed.')).toHaveFocus();
    expect(sentBody(fetchMock, 3)).toEqual({
      version: 2,
      findings: [
        { reference: 'SAN-0001', finding: 'FalsePositive', reason: 'DifferentDateOfBirth' },
        { reference: 'PEP-0002', finding: 'FalsePositive', reason: 'DifferentName' },
      ],
    });
  });

  it('offers no reason about a value that is the same or not on the list, and says why', async () => {
    await openCase(startedCase, ['Analyst']);
    await choose('SAN-0001', /false positive/);
    await choose('PEP-0002', /false positive/);

    expect(reasonsOf('SAN-0001')).toEqual(['Choose…', 'Different name', 'Different date of birth']);
    expect(screen.getByLabelText('Why is SAN-0001 another person?')).toHaveAccessibleDescription(
      /The nationality is the same/,
    );
    expect(reasonsOf('PEP-0002')).toEqual(['Choose…', 'Different name']);
    expect(screen.getByLabelText('Why is PEP-0002 another person?')).toHaveAccessibleDescription(
      /The list has no date of birth for this entry.*The list has no nationality for this entry/,
    );
  });

  it('offers no different name when the names are equal, and shows it beside the score', async () => {
    const [first] = reviewCase.hits;
    await openCase({ ...startedCase, hits: [{ ...first, sameName: true, score: 1 }] }, ['Analyst']);
    await choose('SAN-0001', /false positive/);

    expect(screen.getByRole('row', { name: /^Name\s*Same, score 1\.0000/ })).toBeVisible();
    expect(reasonsOf('SAN-0001')).toEqual(['Choose…', 'Different date of birth']);
    expect(screen.getByLabelText('Why is SAN-0001 another person?')).toHaveAccessibleDescription(
      /The name is the same, so it cannot be a reason/,
    );
  });

  it('says that only two answers are possible when no reason is left', async () => {
    const [, second] = reviewCase.hits;
    await openCase({ ...startedCase, hits: [{ ...second, sameName: true, score: 1 }] }, ['Analyst']);

    const group = screen.getByRole('radiogroup', { name: 'What is PEP-0002?' });
    expect(group).toHaveAccessibleDescription(/The name is the same.*so only two answers are possible/);
    expect(within(group).getAllByRole('radio')).toHaveLength(2);
    expect(within(group).queryByRole('radio', { name: /false positive/ })).not.toBeInTheDocument();
  });

  it('needs every answer first', async () => {
    const { fetchMock } = await openCase(startedCase, ['Analyst']);
    await choose('SAN-0001', /false positive/);
    await choose('PEP-0002', /Unclear/);
    await finish();

    expect((await screen.findByText(/Say what each hit is first/)).parentElement).toHaveFocus();
    expect(screen.queryByRole('group', { name: 'Finish this case?' })).not.toBeInTheDocument();
    await settled();
    expect(fetchMock).toHaveBeenCalledTimes(3);
  });

  it.each([
    ['Standard', /Unclear/, /At least one hit is not a false positive/],
    ['Enhanced', /false positive/, /The tier is Enhanced/],
  ])('sends a %s case with %s to a reviewer', async (tier, finding, why) => {
    const { fetchMock } = await openCase(
      { ...startedCase, tier },
      ['Reviewer'],
      Response.json({ id: caseId, status: 'Escalated', version: 3, outcome: 'Escalated' }),
      Response.json({ ...startedCase, tier, status: 'Escalated', version: 3 }),
      Response.json(assessment),
    );
    await choose('SAN-0001', /false positive/, 'Different name');
    await choose('PEP-0002', finding);
    if (tier === 'Enhanced') {
      await choose('PEP-0002', finding, 'Different name');
    }
    await finish();

    expect(screen.getByRole('group', { name: 'Finish this case?' })).toHaveTextContent('sent to a reviewer');
    expect(screen.getByText(why)).toBeVisible();
    await userEvent.click(screen.getByRole('button', { name: 'Yes, send it to a reviewer' }));

    expect(await screen.findByText('The case was sent to a reviewer.')).toHaveFocus();
    if (tier === 'Standard') {
      expect(sentBody(fetchMock, 3)).toMatchObject({ findings: [{}, { reference: 'PEP-0002', finding: 'Unclear' }] });
    }
  });

  it('works without hits', async () => {
    const { fetchMock } = await openCase(
      { ...startedCase, tier: 'Enhanced', hits: [] },
      ['Analyst'],
      new Promise<Response>(() => undefined),
    );
    expect(screen.getByText(/^No hits\. The case exists because the tier is Enhanced/)).toBeVisible();
    await finish();
    await userEvent.dblClick(screen.getByRole('button', { name: 'Yes, send it to a reviewer' }));

    expect(screen.getByText('Finishing…')).toBeVisible();
    await settled();
    expect(fetchMock).toHaveBeenCalledTimes(4);
    expect(sentBody(fetchMock, 3)).toEqual({ version: 2, findings: [] });
  });

  it.each([
    [() => problem(409, { code: 'case_not_in_progress' }), /not as it was when you opened it/],
    [() => problem(404, { code: 'case_not_found' }), /does not exist any more/],
    [() => problem(403, {}), /not allowed to work on cases/],
    [() => new Response(null, { status: 429, headers: { 'Retry-After': '9' } }), /Try again in 9 s/],
    [() => problem(500, { title: 'Text from the server' }), /no usable answer/],
    [() => problem(401, {}), /Signing in again clears it/],
    [
      () => problem(400, { code: 'invalid_fields', errors: [{ field: 'findings[0].reason', code: 'same_value' }] }),
      /Some findings do not fit/,
    ],
  ])('keeps what was chosen after failure %#', async (answer, message) => {
    const { session } = await openCase(startedCase, ['Analyst'], answer());
    await choose('SAN-0001', /false positive/, 'Different date of birth');
    await choose('PEP-0002', /confirmed match/);
    await finish();
    await userEvent.click(screen.getByRole('button', { name: 'Yes, send it to a reviewer' }));

    expect((await screen.findByText(message)).closest('[tabindex="-1"]')).toHaveFocus();
    expect(screen.queryByText(/Text from the server/)).not.toBeInTheDocument();
    expect(vi.mocked(session.getAccessToken)).toHaveBeenLastCalledWith({ redirect: false });
    expect(screen.getByLabelText('Why is SAN-0001 another person?')).toHaveDisplayValue('Different date of birth');
    expect(screen.getByLabelText('Why is SAN-0001 another person?')).toBeEnabled();
    expect(screen.getByRole('radio', { name: /confirmed match/, checked: true })).toBeVisible();
    if (message.source.startsWith('Some findings')) {
      expect(screen.getByLabelText('Why is SAN-0001 another person?')).toBeInvalid();
      expect(screen.getByText(/found this value to be the same/)).toBeVisible();
    }
  });
});
