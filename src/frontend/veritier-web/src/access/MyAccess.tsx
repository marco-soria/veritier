import { createContext, use, useMemo, useState, type ReactNode } from 'react';
import { getMyAccess, type ApiResult, type MyAccess } from '../api/client.ts';
import { useLoad } from '../api/useLoad.ts';
import { useAuthSession } from '../auth/AuthSession.ts';
import { SearchTextsContext, type SearchTexts } from '../lists/searchTexts.ts';

interface AccessState {
  /** Null while loading. */
  result: ApiResult<MyAccess> | null;
  reload: () => void;
}

const AccessContext = createContext<AccessState | null>(null);

/**
 * Loads the access once and shares it. The key ties it to one signed-in user: signing out or another user removes the
 * component, and with it the access, what the pages loaded, the names that were searched, and any answer that is still on
 * its way.
 */
export function MyAccessProvider({ children }: { children: ReactNode }) {
  const { state, userKey } = useAuthSession();
  return state === 'signedIn' ? <LoadedAccess key={userKey}>{children}</LoadedAccess> : children;
}

function LoadedAccess({ children }: { children: ReactNode }) {
  const [result, reload] = useLoad(getMyAccess);
  const [texts, setTexts] = useState<SearchTexts['texts']>({});
  const searchTexts = useMemo<SearchTexts>(
    () => ({
      texts,
      setText: (list, text) => {
        setTexts((before) => ({ ...before, [list]: text }));
      },
    }),
    [texts],
  );
  return (
    <AccessContext value={{ result, reload }}>
      <SearchTextsContext value={searchTexts}>{children}</SearchTextsContext>
    </AccessContext>
  );
}

export function useAccessState(): AccessState {
  const state = use(AccessContext);
  if (!state) {
    throw new Error('Only pages for signed-in users have an access.');
  }

  return state;
}

/** For the navigation, which is there before the access and also without it. Null until it is known. */
export function useKnownAccess(): MyAccess | null {
  const result = use(AccessContext)?.result;
  return result?.kind === 'ok' ? result.value : null;
}

/** For pages inside SignedInRoutes, which waits for the access. */
export function useMyAccess(): MyAccess {
  const { result } = useAccessState();
  if (result?.kind !== 'ok') {
    throw new Error('The access has not been loaded.');
  }

  return result.value;
}

/** Decides what is shown. The api decides what is allowed. */
export const canPrepareFiles = ({ roles }: MyAccess) => roles.includes('Analyst') || roles.includes('Reviewer');

export const canWorkCases = ({ roles }: MyAccess) => roles.includes('Analyst') || roles.includes('Reviewer');

export const canPublishLists = ({ roles }: MyAccess) => roles.includes('Admin');

export const canReadAudit = ({ roles }: MyAccess) => roles.includes('Admin');

/** Erasing the data of customers. */
export const canRunRetention = ({ roles }: MyAccess): boolean => roles.includes('Admin');
