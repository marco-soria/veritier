import { mayBeYours } from '../api/client.ts';

/** After a write whose answer was lost, the change that is in the way can be the user's own. */
export function MayBeYours({ failure }: { failure: object }) {
  return mayBeYours(failure) && <p>It may be your own change: the answer to it was lost.</p>;
}
