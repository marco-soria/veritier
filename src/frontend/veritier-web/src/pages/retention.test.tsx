import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import {
  accessOf,
  answerReviewOptions,
  answers,
  assessment,
  customerFile,
  decisionAnswers,
  erasedFile,
  fileId,
  noCase,
  refusedDecisions,
  renderApp,
  reviewOptions,
  sentBody,
  settled,
  submittedFile,
} from '../testSupport.tsx';

const signedIn = { state: 'signedIn' } as const;
const secondId = '01990000-0000-7000-8000-000000000002';

const status = (due: number, isCleanupPending = false) => ({
  policyVersion: 1,
  periods: [
    { basis: 'RejectedPeriodOver', status: 'Rejected', days: 7, due },
    { basis: 'ClosedPeriodOver', status: 'Closed', days: 7, due: 0 },
    { basis: 'DraftPeriodOver', status: 'Draft', days: 30, due: 0 },
  ],
  due,
  files: due > 0 ? [{ id: fileId, status: 'Rejected', dueOn: '2027-01-02' }] : [],
  isCleanupPending,
});
const progress = (erased: number, change: object = {}) => ({
  erased,
  refused: [] as string[],
  next: null as string | null,
  left: 0,
  isCleanupPending: false,
  ...change,
});
const click = (name: string) => userEvent.click(screen.getByRole('button', { name }));
const posts = (fetchMock: ReturnType<typeof answers>) =>
  fetchMock.mock.calls.flatMap(([, init], index) => (init?.method === 'POST' ? [sentBody(fetchMock, index)] : []));

describe('the page "Retention"', () => {
  it('is only for an admin, also in the header', async () => {
    const fetchMock = answers(accessOf('Analyst', 'Reviewer'));
    renderApp('/retention', signedIn);

    expect(await screen.findByText(/Only an admin can erase/)).toBeVisible();
    expect(screen.queryByRole('link', { name: 'Retention' })).not.toBeInTheDocument();
    await settled();
    expect(fetchMock).toHaveBeenCalledTimes(1);
  });

  it('shows the policy with its warning, and nothing to erase', async () => {
    answers(accessOf('Admin'), Response.json(status(0)));
    renderApp('/retention', signedIn);

    expect(await screen.findByText('No file is due.')).toBeVisible();
    expect(screen.getByRole('link', { name: 'Retention' })).toHaveAttribute('aria-current', 'page');
    expect(screen.getByText('7 days after the rejection, 0 due now')).toBeVisible();
    expect(screen.getByText('30 days after the last change, 0 due now')).toBeVisible();
    expect(screen.getByText(/are not legal advice/)).toBeVisible();
    expect(within(screen.getByRole('main')).queryByRole('button')).not.toBeInTheDocument();
  });

  it('goes on until there is no next file, although a refused one stays due, and names it', async () => {
    let answerSecond: (response: Response) => void = () => undefined;
    const second = new Promise<Response>((resolve) => (answerSecond = resolve));
    const fetchMock = answers(
      accessOf('Admin'),
      Response.json(status(27)),
      Response.json(progress(24, { refused: [secondId], next: 'cursor', left: 3 })),
      second,
      Response.json(status(1)),
    );
    renderApp('/retention', signedIn);
    await screen.findByText(/The period of 27 files is over\. The first 1:/);
    expect(screen.getByRole('link', { name: 'File 01990000-0000' })).toHaveAttribute(
      'href',
      `/customer-files/${fileId}`,
    );

    await click('Erase the 27 files that are due');
    expect(screen.getByRole('group', { name: 'Erase 27 files?' })).toHaveTextContent('Nothing brings it back.');
    await settled();
    expect(posts(fetchMock)).toEqual([]);
    await click('Yes, erase them');

    const words = await screen.findByText('Erasing… 24 files erased. 3 due.');
    expect(words.parentElement).toHaveFocus();
    expect(screen.queryByRole('button', { name: /^Erase/ })).not.toBeInTheDocument();
    expect(screen.getByText('7 days after the rejection')).toBeVisible();
    expect(screen.queryByText(/due now/)).not.toBeInTheDocument();
    answerSecond(Response.json(progress(2, { left: 1 })));

    const done = await screen.findByText('The run is complete. 26 files erased.');
    expect(done.parentElement).toHaveFocus();
    expect(done.parentElement).toHaveTextContent(
      '1 file was not erased, because it does not agree with the audit trail.',
    );
    expect(within(done.parentElement as HTMLElement).getByRole('link', { name: 'File 01990000-0000' })).toHaveAttribute(
      'href',
      `/customer-files/${secondId}`,
    );
    expect(screen.getByRole('link', { name: 'Check the trail in Audit' })).toHaveAttribute('href', '/audit');
    expect(posts(fetchMock)).toEqual([{ after: null }, { after: 'cursor' }]);
    expect(await screen.findByRole('button', { name: 'Erase the file that is due' })).toBeVisible();
    expect(screen.getByText('7 days after the rejection, 1 due now')).toBeVisible();
  });

  it('stops at a failure and goes on where it stopped, when the user says so', async () => {
    const fetchMock = answers(
      accessOf('Admin'),
      Response.json(status(2)),
      Response.json(progress(1, { next: 'cursor', left: 1 })),
      new Response(null, { status: 503 }),
      Response.json(status(1)),
      Response.json(progress(1)),
      Response.json(status(0)),
    );
    renderApp('/retention', signedIn);
    await screen.findByText(/The period of 2 files is over/);
    await click('Erase the 2 files that are due');
    await click('Yes, erase them');

    expect(await screen.findByText('The run stopped. 1 file erased.')).toBeVisible();
    expect(screen.getByText(/more files may be erased already/)).toBeVisible();
    await settled();
    expect(posts(fetchMock)).toHaveLength(2);
    await click('Continue');

    // The answer that was lost had files too.
    expect(await screen.findByText('The run is complete. At least 2 files erased.')).toBeVisible();
    expect(posts(fetchMock)).toEqual([{ after: null }, { after: 'cursor' }, { after: 'cursor' }]);
  });

  it('runs the cleanup again although nothing is due', async () => {
    const fetchMock = answers(
      accessOf('Admin'),
      Response.json(status(0, true)),
      Response.json(progress(0, { isCleanupPending: true })),
      Response.json(status(0, true)),
    );
    renderApp('/retention', signedIn);
    expect(await screen.findByText(/has not finished cleaning up after an earlier erasure/)).toBeVisible();

    await click('Clean up now');

    expect(await screen.findByText(/The next run does it again/)).toBeVisible();
    expect(posts(fetchMock)).toEqual([{ after: null }]);
  });

  it('sends nothing more after the user left it', async () => {
    let answer: (response: Response) => void = () => undefined;
    const first = new Promise<Response>((resolve) => (answer = resolve));
    const fetchMock = answers(accessOf('Admin'), Response.json(status(2)), first);
    renderApp('/retention', signedIn);
    await screen.findByText(/The period of 2 files is over/);
    await click('Erase the 2 files that are due');
    await click('Yes, erase them');
    await userEvent.click(screen.getByRole('link', { name: 'Privacy notice' }));
    expect(await screen.findByText(/kept for 7 days/)).toBeVisible();

    answer(Response.json(progress(1, { next: 'cursor', left: 1 })));

    await new Promise((resolve) => setTimeout(resolve, 20));
    expect(posts(fetchMock)).toHaveLength(1);
  });
});

describe('the end of a relationship', () => {
  const approved = { ...submittedFile, status: 'Approved', nextReviewOn: '2028-12-24' };
  const page = () => [Response.json(assessment), noCase(), ...decisionAnswers(refusedDecisions('not_submitted'))];

  it('needs a reason and two steps, and says that it is final', async () => {
    const closed = {
      ...approved,
      status: 'Closed',
      version: 5,
      erasableOn: '2027-01-02',
      closing: { reason: 'EndedByUs', closedAt: '2026-12-26T10:00:00+00:00' },
    };
    const fetchMock = answers(
      accessOf('Analyst'),
      Response.json(approved),
      ...page(),
      Response.json(closed),
      ...page(),
    );
    renderApp(`/customer-files/${fileId}`, signedIn);
    await screen.findByRole('button', { name: 'End the relationship' });

    await click('End the relationship');
    expect(screen.getByText('Choose a reason first.').parentElement).toHaveFocus();
    await userEvent.selectOptions(screen.getByLabelText('Reason for ending the relationship'), 'We ended it');
    await click('End the relationship');
    const question = screen.getByRole('group', { name: 'End the relationship with this customer?' });
    expect(question).toHaveTextContent('This is final: nobody can open the file again');
    expect(question).toHaveTextContent('Reason: We ended it.');
    await click('Yes, end it');

    expect(await screen.findByText('You ended the relationship with this customer.')).toHaveFocus();
    expect(posts(fetchMock)).toEqual([{ version: 4, reason: 'EndedByUs' }]);
    expect(screen.getByText('The relationship with the customer ended. We ended it.')).toBeVisible();
    expect(screen.queryByRole('button', { name: 'End the relationship' })).not.toBeInTheDocument();
  });

  const hit = { ...(assessment.run.hits as object[])[0], novelty: 'NewEntry' };
  const compared = (newHits: object[]) => ({
    ...reviewOptions,
    comparison: {
      notComparedWith: null,
      newest: { listId: secondId, listNumber: 2, comparedAt: '2026-12-24T10:00:00+00:00', newHits },
    },
  });

  it.each([
    [
      'new hits',
      'Approved',
      compared([hit]),
      /new hits on list version 2 that nobody reviewed\. The alert ends without/,
    ],
    ['a review', 'InReview', reviewOptions, /This file is in review\. The review ends without a decision\./],
    ['no answer about them', 'Approved', {}, /It is not known now whether this file has new hits/],
    ['no new hits', 'Approved', compared([]), null],
    ['no comparison', 'Approved', reviewOptions, null],
    ['a request for information', 'InformationRequested', reviewOptions, null],
  ])('warns about %s and does not refuse', async (_, fileStatus, options, warning) => {
    answerReviewOptions(options);
    answers(accessOf('Analyst'), Response.json({ ...approved, status: fileStatus }), ...page());
    renderApp(`/customer-files/${fileId}`, signedIn);
    await userEvent.selectOptions(await screen.findByLabelText('Reason for ending the relationship'), 'We ended it');
    await waitFor(() => {
      expect(screen.queryByText('Loading the review…')).not.toBeInTheDocument();
    });
    await click('End the relationship');

    const question = screen.getByRole('group', { name: 'End the relationship with this customer?' });
    const warnings = /new hits|in review|without/;
    if (warning) {
      expect(question).toHaveTextContent(warning);
    } else {
      expect(question).not.toHaveTextContent(warnings);
    }
    expect(within(question).getByRole('button', { name: 'Yes, end it' })).toBeVisible();
  });

  it.each([
    ['stale_version', 409, /was not ended\. The file is not as it was/],
    ['not_closable', 409, /was not ended\. The file is not as it was/],
    ['customer_file_not_found', 404, /was not ended, because the file does not exist/],
    ['other', 403, /not allowed to do it/],
  ])('says what happened after %s', async (code, httpStatus, words) => {
    const fetchMock = answers(accessOf('Reviewer'), Response.json(approved), ...page());
    renderApp(`/customer-files/${fileId}`, signedIn);
    await userEvent.selectOptions(await screen.findByLabelText('Reason for ending the relationship'), 'We ended it');
    // Every request of the page has its answer before the others get this one.
    await settled();
    fetchMock.mockImplementation(() => Promise.resolve(Response.json({ code }, { status: httpStatus })));
    await click('End the relationship');
    await click('Yes, end it');

    expect(await screen.findByText(words)).toBeVisible();
  });

  it.each([
    ['a guest', [], 'Approved'],
    ['an admin', ['Admin'], 'Approved'],
    ['an analyst with a submitted file', ['Analyst'], 'Submitted'],
    ['an analyst with a rejected file', ['Analyst'], 'Rejected'],
  ])('is not offered to %s', async (_, roles, fileStatus) => {
    const file = { ...approved, status: fileStatus, erasableOn: fileStatus === 'Rejected' ? '2027-01-02' : null };
    answers(accessOf(...roles), Response.json(file), ...page());
    renderApp(`/customer-files/${fileId}`, signedIn);

    expect(await screen.findByRole('heading', { name: 'Personal details' })).toBeVisible();
    expect(screen.queryByRole('button', { name: 'End the relationship' })).not.toBeInTheDocument();
    expect(screen.queryAllByText('2 January 2027')).toHaveLength(fileStatus === 'Rejected' ? 1 : 0);
  });
});

describe('a draft that the customer wants to be erased', () => {
  const draft = { ...customerFile, erasableOn: '2027-01-20' };
  const start = 'Erase at the customer’s request';

  it('is erased by an admin in two steps', async () => {
    const fetchMock = answers(
      accessOf('Admin'),
      Response.json(draft),
      Response.json({ ...erasedFile, erasure: { ...erasedFile.erasure, basis: 'DraftOnRequest' } }),
    );
    renderApp(`/customer-files/${fileId}`, signedIn);
    expect(await screen.findByText(/it can be erased anyway from 20 January 2027/)).toBeVisible();

    await click(start);
    expect(screen.getByRole('group', { name: 'Erase the data of this customer?' })).toHaveTextContent(
      'Nothing brings it back.',
    );
    await click('Yes, erase it');

    expect(await screen.findByText('You erased the data of this customer.')).toHaveFocus();
    expect(posts(fetchMock)).toEqual([{ version: 3 }]);
    expect(screen.getByRole('heading', { level: 1, name: 'Erased file 01990000-0000' })).toBeVisible();
    expect(screen.getByText(/The customer asked for it while the file was a draft\./)).toBeVisible();
    expect(screen.queryByText(/Zyxwina/)).not.toBeInTheDocument();
  });

  it('is not erased when it does not agree with the trail', async () => {
    answers(accessOf('Admin'), Response.json(draft), Response.json({ code: 'trail_mismatch' }, { status: 409 }));
    renderApp(`/customer-files/${fileId}`, signedIn);
    await screen.findByRole('button', { name: start });
    await click(start);
    await click('Yes, erase it');

    expect(await screen.findByText(/^Nothing was erased, because this file does not agree/)).toBeVisible();
    expect(screen.getByRole('link', { name: 'Check the trail in Audit' })).toHaveAttribute('href', '/audit');
  });

  it('is not offered to an analyst', async () => {
    answers(accessOf('Analyst'), Response.json(draft));
    renderApp(`/customer-files/${fileId}`, signedIn);

    expect(await screen.findByRole('button', { name: 'Submit' })).toBeVisible();
    expect(screen.queryByRole('button', { name: start })).not.toBeInTheDocument();
  });
});
