import { createContext, use } from 'react';

/** The lists that can be searched by name. */
export type SearchableList = 'customerFiles' | 'cases' | 'decisions' | 'reviews';

export interface SearchTexts {
  texts: Partial<Record<SearchableList, string>>;
  setText: (list: SearchableList, text: string) => void;
}

/**
 * What was typed to find a name, while the app is open: Back finds a list as it was. Only in memory, never in the address, the
 * history or the storage of the browser (ADR-0019). The provider goes away when the user signs out, and the names with it.
 */
export const SearchTextsContext = createContext<SearchTexts | null>(null);

export function useSearchText(list: SearchableList): [text: string, setText: (text: string) => void] {
  const context = use(SearchTextsContext);
  if (!context) {
    throw new Error('Only pages for signed-in users can search.');
  }

  return [
    context.texts[list] ?? '',
    (text) => {
      context.setText(list, text);
    },
  ];
}
