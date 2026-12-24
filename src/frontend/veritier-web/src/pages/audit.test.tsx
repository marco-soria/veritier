import { screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import {
  accessOf,
  answers,
  answersWithHistory,
  auditEntry,
  auditGroups,
  auditReport,
  caseId,
  customerFile,
  fileId,
  renderApp,
  sentBody,
  settled,
} from '../testSupport.tsx';

const signedIn = { state: 'signedIn' } as const;
const page = (items: object[], next: number | null = null) => Response.json({ items, next });

/** The page of the Admin, with an empty trail that has an entry after a check. */
async function openAudit(...responses: Parameters<typeof answers>) {
  const fetchMock = answers(accessOf('Admin'), page([]), ...responses, page([{ ...auditEntry, sequence: 77 }]));
  renderApp('/audit', signedIn);
  await screen.findByText('There are no entries yet.');
  return fetchMock;
}

const runCheck = () => userEvent.click(screen.getByRole('button', { name: 'Run the check' }));

describe('the navigation', () => {
  it.each([[['Admin'], true] as const, [['Analyst', 'Reviewer'], false] as const, [[], false] as const])(
    'for %j has "Audit": %s',
    async (roles, isThere) => {
      answers(accessOf(...roles));
      renderApp('/access', signedIn);
      await screen.findByRole('heading', { level: 1, name: 'Your access' });

      expect(screen.queryAllByRole('link', { name: 'Audit' })).toHaveLength(isThere ? 1 : 0);
    },
  );

  it('keeps the theme, the other links and "Sign out" when the access cannot be loaded', async () => {
    answers(new Response(null, { status: 500 }));
    const { session } = renderApp('/audit', signedIn);
    expect(await screen.findByText('Your access could not be loaded.')).toBeVisible();

    const header = within(screen.getByRole('banner'));
    expect(header.getByRole('link', { name: 'Customer files' })).toBeVisible();
    expect(header.queryByRole('link', { name: 'Audit' })).not.toBeInTheDocument();
    await userEvent.click(header.getByRole('button', { name: 'Switch to dark theme' }));
    expect(header.getByRole('button', { name: 'Switch to light theme' })).toBeVisible();
    await userEvent.click(header.getByRole('button', { name: 'Sign out' }));
    expect(session.signOut).toHaveBeenCalledOnce();
  });

  it.each(['/', '/audit', '/privacy'])('makes no request for a visitor at %s', async (path) => {
    const fetchMock = answers();
    renderApp(path);

    expect(screen.getByRole('heading', { level: 1 })).toBeVisible();
    await settled();
    expect(fetchMock).not.toHaveBeenCalled();
  });
});

describe('the audit page', () => {
  it('explains itself to somebody who is not an admin, without a request', async () => {
    const fetchMock = answers(accessOf('Reviewer'));
    renderApp('/audit', signedIn);

    expect(await screen.findByText(/Only an admin can read the whole audit trail/)).toBeVisible();
    expect(screen.queryByRole('button', { name: 'Run the check' })).not.toBeInTheDocument();
    await settled();
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it('shows the trail with links and hashes, and the next page', async () => {
    const fetchMock = answers(
      accessOf('Admin'),
      page([{ ...auditEntry, sequence: 15 }], 15),
      page([{ ...auditEntry, sequence: 14, action: null, subject: null, stateAfter: null }]),
    );
    renderApp('/audit', signedIn);

    const first = (await screen.findByText('Entry 15:')).closest('li');
    expect(first).toHaveTextContent('Entry 15: Submitted by somebody else (Analyst)');
    expect(first).toHaveTextContent('New status: Submitted');
    expect(first).toHaveTextContent('Screening list version 1. Risk policy version 1');
    expect(first).toHaveTextContent(auditEntry.hash);
    expect(screen.getByRole('link', { name: 'Open the customer file' })).toHaveAttribute(
      'href',
      `/customer-files/${fileId}`,
    );
    await userEvent.click(screen.getByRole('button', { name: 'Show more' }));

    expect(await screen.findByText('Unknown action')).toBeVisible();
    expect(screen.getByText('This entry was changed, or written by a newer release.')).toBeVisible();
    expect(fetchMock.mock.lastCall?.[0]).toBe('/api/v1/audit/entries?after=15');
  });

  it('loads the entries again after a check, and not after one that did not run', async () => {
    const fetchMock = await openAudit(new Response(null, { status: 500 }), Response.json(auditReport));
    await runCheck();
    expect(await screen.findByText(/no usable answer/)).toBeVisible();
    await settled();
    expect(fetchMock).toHaveBeenCalledTimes(3);

    await runCheck();
    expect(await screen.findByText('Entry 77:')).toBeVisible();
    expect(fetchMock.mock.lastCall?.[0]).toBe('/api/v1/audit/entries');
  });

  it('never says that everything matches while something was not checked, and offers no head', async () => {
    await openAudit(
      Response.json({
        ...auditReport,
        groups: [
          { group: 'Cases', failures: 0, notChecked: 2 },
          { group: 'Head', failures: 0, notChecked: 1 },
        ],
      }),
    );
    await runCheck();

    expect(await screen.findByText('The check is not complete: 3 rows could not be checked.')).toBeVisible();
    expect(screen.getByText(/^The kept head could not be compared/)).toBeVisible();
    expect(screen.queryByText('Everything matches.')).not.toBeInTheDocument();
    expect(screen.queryByText('The kept head still matches.')).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Copy the head' })).not.toBeInTheDocument();
  });

  it('says before a check what it does not prove', async () => {
    await openAudit();

    expect(screen.getByText(/personal details or the declared data/)).toBeVisible();
    expect(screen.getByText(/creation time or the version/)).toBeVisible();
    expect(screen.getByText(/entries of a published screening list/)).toBeVisible();
    expect(screen.getByText(/only found with a kept head/)).toBeVisible();
    expect(screen.getByText(/write the whole trail again/)).toBeVisible();
  });

  it('says in one sentence that everything matches, then each group, and copies the head', async () => {
    const fetchMock = await openAudit(Response.json(auditReport));
    const user = userEvent.setup();
    await runCheck();

    expect((await screen.findByText('Everything matches.')).closest('[role="status"]')).not.toBeNull();
    expect(sentBody(fetchMock, 2)).toEqual({});
    expect(
      screen.getByText(
        /15 entries, 2 files, 3 assessments, 2 cases, 1 decision, 1 review, 4 comparisons with a new list and 1 ended relationship\.$/,
      ),
    ).toBeVisible();
    expect(screen.getAllByText('No problems.')).toHaveLength(auditGroups.length);
    expect(screen.queryByText(/kept head (still|does)/)).not.toBeInTheDocument();
    expect(screen.queryByRole('heading', { name: 'Problems' })).not.toBeInTheDocument();

    const head = `15 ${'a'.repeat(64)}`;
    expect(screen.getByText(head)).toBeVisible();
    await user.click(screen.getByRole('button', { name: 'Copy the head' }));
    expect(await screen.findByText('The head was copied.')).toBeVisible();
    expect(await navigator.clipboard.readText()).toBe(head);

    vi.spyOn(navigator.clipboard, 'writeText').mockRejectedValue(new Error('refused'));
    await user.click(screen.getByRole('button', { name: 'Copy the head' }));
    expect(await screen.findByText(/did not copy it/)).toBeVisible();
  });

  it('lists the problems in words, with links to what is still there', async () => {
    const failure = { group: 'Cases', code: 'case_changed', sequence: null, subject: 'ReviewCase', subjectId: caseId };
    await openAudit(
      Response.json({
        ...auditReport,
        failureCount: 230,
        groups: [
          { group: 'StoredValues', failures: 1, notChecked: 0 },
          { group: 'Cases', failures: 229, notChecked: 1 },
          { group: 'FourEyes', failures: 0, notChecked: 2 },
        ],
        failures: [
          { group: 'StoredValues', code: 'unreadable_value', sequence: 9, subject: 'ReviewCase', subjectId: caseId },
          failure,
          { ...failure, code: 'case_deleted' },
          { ...failure, code: 'text_of_the_server' },
        ],
      }),
    );
    await runCheck();

    expect(await screen.findByText('The check found 230 problems.')).toBeVisible();
    expect(screen.getByText('The first 4 of 230 problems.')).toBeVisible();
    expect(screen.getByText('1 problem.')).toBeVisible();
    expect(screen.getByText(/^229 problems\. 1 row could not be checked/)).toBeVisible();
    expect(screen.getByText(/^2 rows could not be checked/)).toBeVisible();
    expect(screen.getByText(/changed, or written by a newer release/)).toBeVisible();
    expect(screen.getByText('Stored values', { selector: 'strong' }).parentElement).toHaveTextContent(
      'Stored values, entry 9',
    );
    // Not for the deleted case, nor for the one that may not open.
    expect(screen.getAllByRole('link', { name: 'Open the case' })).toHaveLength(2);
    expect(screen.getAllByText(`Id ${caseId}`)).toHaveLength(2);
    expect(screen.queryByText(/text_of_the_server/)).not.toBeInTheDocument();
    // The api returns the head, but it is not worth keeping.
    expect(screen.getByText(/would confirm a trail that already has a problem/)).toBeVisible();
    expect(screen.queryByText(new RegExp(auditReport.head.hash))).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Copy the head' })).not.toBeInTheDocument();
  });

  it.each([
    [0, null, 'The kept head still matches.'],
    [1, 'head_changed', /does not match\. The entry of the kept head is there, but/],
    [1, 'head_missing', /does not match\. .* not in the trail any more/],
  ])('says what became of a kept head: %i %s', async (failures, code, text) => {
    const fetchMock = await openAudit(
      Response.json({
        ...auditReport,
        failureCount: failures,
        groups: [...auditGroups, { group: 'Head', failures, notChecked: 0 }],
        failures: code ? [{ group: 'Head', code, sequence: 9, subject: null, subjectId: null }] : [],
      }),
    );
    await userEvent.type(screen.getByRole('textbox', { name: 'Kept head' }), '9 abc{Enter}');

    expect(await screen.findByText(text)).toBeVisible();
    expect(sentBody(fetchMock, 2)).toEqual({ sequence: '9', hash: 'abc' });
  });

  it('keeps what was typed when it is not a head', async () => {
    await openAudit(Response.json({ code: 'malformed_request' }, { status: 400 }));
    const field = screen.getByRole('textbox', { name: 'Kept head' });
    await userEvent.type(field, 'first{Enter}');

    expect(await screen.findByText(/^This is not a head/)).toBeVisible();
    expect(field).toHaveValue('first');
    expect(field).toBeInvalid();
  });

  it.each([
    [Response.json({ code: 'check_running' }, { status: 409 }), /Another check is running/],
    [new Response(null, { status: 500 }), /no usable answer/],
    [new Response(null, { status: 401 }), 'Your session is no longer valid.'],
  ])('explains a check that did not run (%#)', async (answer, text) => {
    await openAudit(answer);
    await runCheck();

    expect(await screen.findByText(text)).toBeVisible();
    expect(screen.queryByRole('heading', { name: 'Result by group' })).not.toBeInTheDocument();
  });

  it('sends one request for two clicks', async () => {
    const fetchMock = await openAudit(new Promise<Response>(() => undefined));
    await userEvent.dblClick(screen.getByRole('button', { name: 'Run the check' }));

    expect(screen.getByText('Checking…')).toBeVisible();
    await settled();
    expect(fetchMock).toHaveBeenCalledTimes(3);
  });
});

describe('the history of a file', () => {
  const open = async (...history: Parameters<typeof answers>) => {
    answersWithHistory(history, accessOf(), Response.json(customerFile));
    renderApp(`/customer-files/${fileId}`, signedIn);
    const heading = await screen.findByRole('heading', { name: 'History' });
    const section = heading.closest('section');
    if (!section) {
      throw new Error('The heading has no section.');
    }

    return within(section);
  };

  it('is in plain words, and links only to the cases', async () => {
    const ofFile = { ...auditEntry, hash: null };
    const work = { ...ofFile, subject: 'ReviewCase', subjectId: caseId, listVersion: null, policyVersion: null };
    const history = await open(
      page([
        { ...ofFile, sequence: 2, action: 'CustomerFileCreated', by: 'You', stateAfter: 'Draft' },
        { ...ofFile, sequence: 3 },
        { ...work, sequence: 4, action: 'ReviewCaseOpened', by: 'System', roles: [], stateAfter: 'Open' },
        { ...work, sequence: 5, action: 'ReviewCaseFinished', stateBefore: 'InProgress', stateAfter: 'Escalated' },
        { ...ofFile, sequence: 6, action: null, stateBefore: null, stateAfter: null, roles: [] },
      ]),
    );

    const items = (await history.findAllByRole('listitem')).map((item) => item.textContent);
    expect(items[0]).toMatch(/^Created by you \(Analyst\)/);
    expect(items[1]).toMatch(
      /^Submitted by somebody else \(Analyst\).*Screening list version 1\. Risk policy version 1$/,
    );
    expect(items[2]).toMatch(/^Case opened by the system\d.*New status: Open/);
    expect(items[3]).toContain('New status: Sent to a reviewer');
    expect(items[4]).toContain('changed, or written by a newer release');
    expect(history.getAllByRole('link').map((link) => link.getAttribute('href'))).toEqual([
      `/cases/${caseId}`,
      `/cases/${caseId}`,
    ]);
    expect(history.queryByText(/Hash|Entry/)).not.toBeInTheDocument();
  });

  it('can fail alone and be loaded again', async () => {
    const history = await open(new Response(null, { status: 500 }), page([auditEntry]));
    expect(await history.findByText('The history could not be loaded.')).toBeVisible();
    expect(screen.getByRole('heading', { name: 'Personal details' })).toBeVisible();

    await userEvent.click(history.getByRole('button', { name: 'Try again' }));
    expect(await history.findByText('Submitted')).toBeVisible();
  });
});
