import { cleanup, screen, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it } from 'vitest';
import {
  accessOf,
  answers,
  assessment,
  customerFile,
  decisionAnswers,
  fileId,
  listPage,
  noCase,
  renderApp,
  reviewCaseItem,
  riskPolicy,
  sentBody,
  settled,
  submittedFile,
} from '../testSupport.tsx';

const signedIn = { state: 'signedIn' } as const;

async function openDraft(...responses: Parameters<typeof answers>) {
  const fetchMock = answers(accessOf('Analyst'), Response.json(customerFile), ...responses);
  renderApp(`/customer-files/${fileId}`, signedIn);
  await userEvent.click(await screen.findByRole('button', { name: 'Submit' }));
  return { fetchMock, question: screen.getByRole('group', { name: 'Submit this file?' }) };
}

const confirm = () => userEvent.click(screen.getByRole('button', { name: 'Yes, submit it' }));

describe('submitting', () => {
  it('takes two steps, says that nobody can undo it, and shows the tier', async () => {
    const { fetchMock, question } = await openDraft(Response.json(submittedFile), Response.json(assessment), noCase());
    expect(question).toHaveFocus();
    expect(question).toHaveTextContent(
      'nobody can edit it or withdraw it, unless the decision is to request information.',
    );
    expect(question).toHaveTextContent('Whoever submits a file cannot decide on it later.');
    await settled();
    expect(fetchMock).toHaveBeenCalledTimes(2);

    await confirm();

    expect(await screen.findByText('The file was submitted.')).toHaveFocus();
    expect(sentBody(fetchMock, 2)).toEqual({ version: 3 });
    expect(screen.getByText('Enhanced, 80 points')).toBeVisible();
    expect(await screen.findByRole('table', { name: 'Points by factor' })).toBeVisible();
    expect(screen.queryByRole('link', { name: 'Edit' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Submit' })).not.toBeInTheDocument();
  });

  it('can be cancelled, and gives the focus back', async () => {
    const { fetchMock } = await openDraft();
    await userEvent.click(screen.getByRole('button', { name: 'Cancel' }));

    expect(screen.getByRole('button', { name: 'Submit' })).toHaveFocus();
    await settled();
    expect(fetchMock).toHaveBeenCalledTimes(2);
  });

  it('sends one request for two clicks', async () => {
    const { fetchMock } = await openDraft(new Promise<Response>(() => undefined));
    await userEvent.dblClick(screen.getByRole('button', { name: 'Yes, submit it' }));

    expect(screen.getByText('Submitting…')).toBeVisible();
    await settled();
    expect(fetchMock).toHaveBeenCalledTimes(3);
  });

  it.each([
    [409, { code: 'no_screening_list' }, /there is no screening list/],
    [404, { code: 'customer_file_not_found' }, /does not exist any more/],
    [
      400,
      { code: 'invalid_fields', errors: [{ field: 'givenName', code: 'invalid' }] },
      /no letter that can be compared/,
    ],
    [500, {}, /no usable answer/],
    [401, {}, 'Your session is no longer valid.'],
  ])('explains %i %j', async (status, body, message) => {
    await openDraft(Response.json(body, { status }));
    await confirm();

    expect((await screen.findByText(message)).closest('[tabindex="-1"]')).toHaveFocus();
    expect(screen.getByRole('button', { name: 'Submit' })).toBeVisible();
  });

  it.each(['stale_version', 'not_a_draft'])('loads the current file after %s', async (code) => {
    await openDraft(
      Response.json({ code }, { status: 409 }),
      Response.json(submittedFile),
      Response.json(assessment),
      noCase(),
    );
    await confirm();
    await userEvent.click(await screen.findByRole('button', { name: 'Load the current version' }));

    expect(await screen.findByText('Enhanced, 80 points')).toBeVisible();
    expect(screen.queryByText('The file was submitted.')).not.toBeInTheDocument();
  });

  it.each([[[]], [['Admin']]])('is not offered to %j', async (roles) => {
    answers(accessOf(...roles), Response.json(customerFile));
    renderApp(`/customer-files/${fileId}`, signedIn);

    await screen.findByText('ends in 3456');
    expect(screen.queryByRole('button', { name: 'Submit' })).not.toBeInTheDocument();
  });
});

describe('the explanation', () => {
  const open = async (body: object) => {
    answers(accessOf(), Response.json(submittedFile), Response.json(body), noCase());
    renderApp(`/customer-files/${fileId}`, signedIn);
    return within(await screen.findByRole('table', { name: 'Points by factor' }));
  };

  it('has the rules, every point with its cause, the total and the hits', async () => {
    const table = await open(assessment);

    expect(screen.getByText('There is a strong hit on the screening list.')).toBeVisible();
    expect(table.getAllByRole('columnheader').map((cell) => cell.textContent)).toEqual(['Factor', 'Value', 'Points']);
    expect(table.getByRole('row', { name: /^Occupation Cash-intensive trade 25$/ })).toBeVisible();
    expect(table.getByRole('row', { name: /^Country risk Increased.*nationality, issuing country 15$/ })).toBeVisible();
    expect(table.getByRole('row', { name: /^Total 80$/ })).toBeVisible();
    const strong = screen.getByText('Zorvan Quillmar').closest('li');
    expect(strong).toHaveTextContent(/Main name of SAN-0001.*Strong hit, score 0\.9556.*Sanctions/);
    expect(strong).toHaveTextContent('Corroborated by the same date of birth and the same nationality.');
    const weak = screen.getByText('Zorvan Bestrane').closest('li');
    expect(weak).toHaveTextContent(/Another name of PEP-0002.*Weak hit, score 0\.8800.*Only the name matches/);
    expect(screen.getByRole('link', { name: 'screening list version 1' })).toHaveAttribute(
      'href',
      `/screening-lists/${assessment.run.listId}`,
    );
    expect(screen.getByRole('link', { name: 'risk policy version 1' })).toHaveAttribute('href', '/risk-policy');
  });

  it('says in words that there are no rules and no hits', async () => {
    await open({ ...assessment, rules: [], run: { ...assessment.run, hits: [] } });

    expect(screen.getByText(/No rule raised it/)).toBeVisible();
    expect(screen.getByText(/^No hits\./)).toBeVisible();
  });

  it('never shows a code that it does not know', async () => {
    await open({
      ...assessment,
      rules: ['RuleOfANewerRelease'],
      contributions: [{ factor: 'FactorOfANewerRelease', value: 'NewValue', causes: ['NewCause'], points: 5 }],
    });

    expect(screen.getAllByText('Unknown').length).toBeGreaterThan(1);
    expect(screen.queryByText(/NewerRelease|NewValue|NewCause/)).not.toBeInTheDocument();
  });

  it('keeps the tier when the explanation cannot be loaded', async () => {
    answers(
      accessOf(),
      Response.json(submittedFile),
      new Response(null, { status: 500 }),
      noCase(),
      ...decisionAnswers(),
      Response.json(assessment),
    );
    renderApp(`/customer-files/${fileId}`, signedIn);

    expect(await screen.findByText('The explanation of the tier could not be loaded.')).toBeVisible();
    expect(screen.getByText('Enhanced, 80 points')).toBeVisible();
    await userEvent.click(screen.getByRole('button', { name: 'Try again' }));
    expect(await screen.findByRole('table')).toBeVisible();
  });
});

it('the list shows the tier in words', async () => {
  answers(accessOf(), listPage([submittedFile, customerFile]));
  renderApp('/customer-files', signedIn);

  const [first, second] = await screen.findAllByRole('listitem');
  expect(first).toHaveTextContent(/Submitted.*Enhanced tier/);
  expect(second).not.toHaveTextContent('tier');
});

it('the policy page shows bands, rules, factors and countries, marked as demo values', async () => {
  answers(accessOf(), Response.json(riskPolicy));
  renderApp('/risk-policy', signedIn);

  const tiers = within(await screen.findByRole('table', { name: /each tier/ }));
  expect(screen.getByText(/These are demo values/)).toBeVisible();
  for (const row of ['Simplified 0 to 29 36 months', 'Standard 30 to 59 24 months', 'Enhanced 60 or more 12 months']) {
    expect(tiers.getByRole('row', { name: row })).toBeVisible();
  }
  expect(screen.getByRole('row', { name: 'There is a weak hit on the screening list. Standard' })).toBeVisible();
  expect(
    within(screen.getByRole('table', { name: 'Occupation' })).getByRole('row', { name: 'Cash-intensive trade 25' }),
  ).toBeVisible();
  expect(screen.getByRole('row', { name: 'Zefronia (invented) High' })).toBeVisible();
});

describe('the case of a submitted file', () => {
  it('has its state in words and a link', async () => {
    answers(accessOf(), Response.json(submittedFile), Response.json(assessment), Response.json(reviewCaseItem));
    renderApp(`/customer-files/${fileId}`, signedIn);

    const link = await screen.findByRole('link', { name: 'Open the case page' });
    expect(link).toHaveAttribute('href', `/cases/${reviewCaseItem.id}`);
    expect(link.parentElement).toHaveTextContent('Open. Open the case page');
  });

  it('is said to be missing, and a draft does not mention it', async () => {
    const fetchMock = answers(accessOf(), Response.json(submittedFile), Response.json(assessment), noCase());
    renderApp(`/customer-files/${fileId}`, signedIn);
    expect(await screen.findByText('This file has no case.')).toBeVisible();
    expect(fetchMock.mock.calls[3]?.[0]).toBe(`/api/v1/customer-files/${fileId}/case`);

    cleanup();
    answers(accessOf(), Response.json(customerFile));
    renderApp(`/customer-files/${fileId}`, signedIn);
    await screen.findByText('ends in 3456');
    expect(screen.queryByText('Review case')).not.toBeInTheDocument();
  });
});
