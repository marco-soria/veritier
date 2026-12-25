import { screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';
import { accessOf, renderApp, sentBody, settled } from '../testSupport.tsx';

const signedIn = { state: 'signedIn' } as const;
type Answer = object | Response | Promise<Response>;

/** The numbers of each reading of the status, the last one again and again, and the answers of the comparison in their order. */
function serve({
  statuses,
  answers = [],
  roles = ['Analyst'],
}: {
  statuses: object[];
  answers?: Answer[];
  roles?: string[];
}) {
  const left = [...statuses];
  const waiting = [...answers];
  const respond = (answer: Answer) =>
    Promise.resolve(answer).then((it) => (it instanceof Response ? it : Response.json(it)));
  const fetchMock = vi.fn<typeof fetch>((input, init) => {
    const path = input as string;
    if (path === '/api/v1/me') {
      return Promise.resolve(accessOf(...roles));
    }
    if (!path.endsWith('/reviews/screening')) {
      return Promise.resolve(Response.json({ items: [], next: null, total: 0, nextDueOn: null }));
    }
    return init?.method === 'POST'
      ? respond(waiting.shift() ?? Response.error())
      : respond((left.length > 1 ? left.shift() : left[0]) ?? Response.error());
  });
  vi.stubGlobal('fetch', fetchMock);
  const posts = () =>
    fetchMock.mock.calls.flatMap(([, init], index) => (init?.method === 'POST' ? [sentBody(fetchMock, index)] : []));
  const lists = () => fetchMock.mock.calls.filter(([path]) => (path as string).startsWith('/api/v1/reviews?')).length;
  return { posts, lists };
}

const status = (notCompared: number, withNewHits = 0) => ({ listNumber: 2, notCompared, withNewHits });
const progress = (compared: number, withNewHits: number, left: number) => ({
  listNumber: 2,
  compared,
  withNewHits,
  left,
});
const compare = async () => userEvent.click(await screen.findByRole('button', { name: 'Compare them now' }));
const button = () => screen.queryByRole('button', { name: 'Compare them now' });

describe('the comparison with the active list', () => {
  it('repeats the request until none is left, and then says the result and loads the list again', async () => {
    let answerSecond: (response: Response) => void = () => undefined;
    const second = new Promise<Response>((resolve) => (answerSecond = resolve));
    const { posts, lists } = serve({ statuses: [status(60), status(0, 2)], answers: [progress(50, 1, 10), second] });
    renderApp('/reviews', signedIn);
    expect(
      await screen.findByText('60 approved files were not compared with the active screening list, version 2.'),
    ).toBeVisible();
    const before = lists();

    await compare();

    const words = await screen.findByText(
      /^Comparing… 50 approved files compared with version 2, 1 with new hits\. 10 left\.$/,
    );
    expect(words.parentElement).toHaveFocus();
    expect(screen.getByText(/You can leave this page/)).toBeVisible();
    expect(button()).not.toBeInTheDocument();
    answerSecond(Response.json(progress(10, 1, 0)));

    const done = await screen.findByText(
      'The comparison is complete. 60 approved files compared with version 2, 2 with new hits.',
    );
    expect(done.parentElement).toHaveFocus();
    expect(posts()).toEqual([{ listNumber: 2 }, { listNumber: 2 }]);
    expect(await screen.findByText('2 approved files have new hits and need a review.')).toBeVisible();
    expect(screen.getByRole('link', { name: 'Show the files with new hits' })).toHaveAttribute(
      'href',
      '/reviews?status=NewHits',
    );
    expect(screen.getByText(/^No approved file waits to be compared/)).toBeVisible();
    await waitFor(() => {
      expect(lists()).toBe(before + 1);
    });
  });

  it('stops when a request makes no progress and files are left', async () => {
    const { posts } = serve({
      statuses: [status(3)],
      answers: [progress(1, 0, 2), progress(0, 0, 2), progress(0, 0, 2)],
    });
    renderApp('/reviews', signedIn);

    await compare();

    expect(await screen.findByText('2 approved files could not be compared now. Try again later.')).toBeVisible();
    expect(posts()).toHaveLength(2);
    expect(await screen.findByRole('button', { name: 'Compare them now' })).toBeVisible();
  });

  it('goes on when somebody else compared the files of a request', async () => {
    const { posts } = serve({ statuses: [status(60)], answers: [progress(0, 0, 10), progress(10, 0, 0)] });
    renderApp('/reviews', signedIn);

    await compare();

    expect(await screen.findByText(/^The comparison is complete\. 10 approved files compared/)).toBeVisible();
    expect(posts()).toHaveLength(2);
  });

  it.each([
    [Response.json({ code: 'list_changed' }, { status: 409 }), /^Another list version is active now/, null],
    [
      new Response(null, { status: 429, headers: { 'Retry-After': '7' } }),
      'Too many requests. Try again in 7 s.',
      'Continue',
    ],
    [new Response(null, { status: 401 }), 'Your session is no longer valid.', 'Sign in again'],
    [new Response(null, { status: 500 }), 'There was no usable answer.', 'Continue'],
    [new Response(null, { status: 503 }), /more files may be compared already/, 'Continue'],
  ])('stops on a failure and says what was saved (%#)', async (answer, words, offered) => {
    const { posts } = serve({ statuses: [status(60), status(10)], answers: [progress(50, 0, 10), answer] });
    renderApp('/reviews', signedIn);

    await compare();

    expect(await screen.findByText(words)).toBeVisible();
    expect(screen.getByText(/^The comparison stopped\. 50 approved files compared/)).toBeVisible();
    expect(await screen.findByText(/^10 approved files were not compared/)).toBeVisible();
    expect(posts()).toHaveLength(2);
    if (offered) {
      expect(screen.getByRole('button', { name: offered })).toBeVisible();
    }
  });

  it('goes on after a failure where it stopped', async () => {
    const answers = [progress(50, 2, 20), new Response(null, { status: 503 }), progress(10, 1, 0)];
    const { posts } = serve({ statuses: [status(70), status(10), status(0)], answers });
    renderApp('/reviews', signedIn);
    await compare();
    await screen.findByRole('button', { name: 'Compare them now' });

    await userEvent.click(screen.getByRole('button', { name: 'Continue' }));

    // The answer that was lost had files too.
    expect(
      await screen.findByText(/^The comparison is complete\. At least 60 approved files .* 3 with new hits/),
    ).toBeVisible();
    expect(posts()).toHaveLength(3);
  });

  it('ends when the user leaves the page', async () => {
    let answer: (response: Response) => void = () => undefined;
    const first = new Promise<Response>((resolve) => (answer = resolve));
    const { posts } = serve({ statuses: [status(60)], answers: [first, progress(10, 0, 0)] });
    renderApp('/reviews', signedIn);
    await compare();

    await userEvent.click(within(screen.getByRole('navigation')).getByRole('link', { name: 'Customer files' }));
    await screen.findByRole('heading', { level: 1, name: 'Customer files' });
    answer(Response.json(progress(50, 0, 10)));
    await settled();

    expect(posts()).toHaveLength(1);
  });

  it.each([[[]], [['Admin']]])('shows %j the numbers without the button', async (roles) => {
    serve({ statuses: [status(1, 1)], roles });
    renderApp('/reviews', signedIn);

    expect(
      await screen.findByText('1 approved file was not compared with the active screening list, version 2.'),
    ).toBeVisible();
    expect(screen.getByText(/An analyst or a reviewer compares them\./)).toBeVisible();
    expect(screen.getByText('1 approved file has new hits and needs a review.')).toBeVisible();
    // The two numbers are no parts of a total.
    expect(screen.getByText(/so a file can be in both numbers\./)).toBeVisible();
    expect(button()).not.toBeInTheDocument();
  });

  it('says nothing before the first list', async () => {
    serve({ statuses: [{ listNumber: null, notCompared: 0, withNewHits: 0 }] });
    renderApp('/reviews', signedIn);

    await screen.findByText('There are no approved files and none in review.');
    await waitFor(() => {
      expect(screen.queryByText(/Loading the comparison/)).not.toBeInTheDocument();
    });
    expect(screen.queryByText(/screening list, version/)).not.toBeInTheDocument();
  });
});
