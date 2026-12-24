import { startTransition, useCallback, useRef, useState, type ReactNode, type SubmitEvent } from 'react';
import { useSearchParams } from 'react-router';
import type { GetAccessToken } from '../api/client.ts';
import type { ListPage, ListResult, LoadList } from '../api/lists.ts';
import { useLoad } from '../api/useLoad.ts';
import { LoadStatus } from '../components/LoadStatus.tsx';
import { PagedList } from '../components/PagedList.tsx';
import { Button } from '../components/ui/Button.tsx';
import { Select } from '../components/ui/Select.tsx';
import { TextField } from '../components/ui/TextField.tsx';
import type { Option } from '../customerFiles/labels.ts';
import { searchMessage } from './searchMessages.ts';
import { useSearchText, type SearchableList } from './searchTexts.ts';
import { useIsWide } from './useIsWide.ts';

export interface Filter {
  /** In the address and for the api. */
  name: string;
  label: string;
  options: Option[];
  /** The code that an address without this filter means. */
  start: string;
}

/** The code of a filter that lets all pass, where no value in the address means something else. */
export const all = 'All';

/** A closed list as a filter that starts with everything. */
export const filterOf = (name: string, label: string, options: Option[]): Filter => ({
  name,
  label,
  options: [{ code: '', label: 'All' }, ...options],
  start: '',
});

export const newestFirst = 'NewestFirst';
export const oldestFirst = 'OldestFirst';
const byAge: Option[] = [
  { code: newestFirst, label: 'Newest first' },
  { code: oldestFirst, label: 'Oldest first' },
];

type Chosen = Record<string, string>;

interface FindListProps<T> {
  list: SearchableList;
  load: LoadList<T>;
  /** The filters there are, given what is chosen. */
  filtersFor: (chosen: Chosen) => Filter[];
  /** The two orders, in the words of this list. */
  orders?: Option[];
  /** The order when the address has none. */
  orderFor: (chosen: Chosen) => string;
  one: string;
  many: string;
  /** What to say when the list has nothing and no criteria were chosen. */
  nothing: string;
  /** What else to say about the first page. */
  noteFor?: (page: ListPage<T>, isFiltered: boolean) => string | null;
  /** A list item with a key. */
  renderItem: (item: T) => ReactNode;
}

const textOf = (value: FormDataEntryValue | null) => (typeof value === 'string' ? value : '');

/** A code that the filter does not have means its start. */
const known = ({ options, start }: Filter, code: string | null) =>
  options.find((option) => option.code === code)?.code ?? start;

/**
 * A list that can be searched by name, filtered and ordered. The filters and the order are in the address. The name is personal,
 * so it is only in memory (ADR-0019).
 */
export function FindList<T>({
  list,
  load,
  filtersFor,
  orders = byAge,
  orderFor,
  one,
  many,
  nothing,
  noteFor,
  renderItem,
}: FindListProps<T>) {
  const [address, setAddress] = useSearchParams();
  const [text, setText] = useSearchText(list);
  const apply = useRef<HTMLButtonElement>(null);
  const isWide = useIsWide();

  /** Reads the filters twice, because one can decide whether another is there. */
  const read = (valueOf: (name: string) => string | null) => {
    const values = (filters: Filter[]) =>
      Object.fromEntries(filters.map((filter) => [filter.name, known(filter, valueOf(filter.name))]));
    const filters = filtersFor(values(filtersFor({})));
    return { filters, chosen: values(filters) };
  };
  const { filters, chosen } = read((name) => address.get(name));
  const order = orders.find(({ code }) => code === address.get('order'))?.code ?? orderFor(chosen);
  const queryOf = (from: Filter[], values: Chosen, by: string) =>
    new URLSearchParams([
      ...from.flatMap(({ name, start }) => (values[name] !== start ? [[name, values[name] ?? '']] : [])),
      ...(by !== orderFor(values) ? [['order', by]] : []),
    ]).toString();
  const query = queryOf(filters, chosen, order);
  const active = new URLSearchParams(query).size;
  const criteria = JSON.stringify({
    text,
    filters: Object.fromEntries([...Object.entries(chosen).filter(([, code]) => code !== all), ['order', order]]),
  });

  const loadPage = useCallback(
    (getAccessToken: GetAccessToken, signal: AbortSignal, after?: string) =>
      load(getAccessToken, signal, JSON.parse(criteria) as Parameters<LoadList<T>>[2], after),
    [load, criteria],
  );
  // The answer keeps its criteria, so that it is never shown under others while the next one loads.
  const loadFirstPage = useCallback(
    async (getAccessToken: GetAccessToken, signal: AbortSignal) => ({
      criteria,
      result: await loadPage(getAccessToken, signal),
    }),
    [criteria, loadPage],
  );
  const [loaded, reload, refresh] = useLoad<{ criteria: string; result: ListResult<T> }>(loadFirstPage);
  const result = loaded?.criteria === criteria ? loaded.result : null;
  const page = result?.kind === 'ok' ? result.value : null;
  const invalid = result?.kind === 'invalidFields' ? result : null;

  const change = (nextText: string, nextQuery: string) => {
    // The control that had the focus can go away. Without a focused field a phone also closes its keyboard over the results.
    apply.current?.focus();
    if (nextText === text && nextQuery === query) {
      refresh();
      return;
    }

    // Together, or the list would be asked for once with each.
    startTransition(() => {
      setText(nextText);
      if (nextQuery !== query) {
        setAddress(nextQuery);
      }
    });
  };

  const submit = (event: SubmitEvent<HTMLFormElement>) => {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    const next = read((name) => textOf(form.get(name)));
    const by = textOf(form.get('order'));
    // Nobody chose the order that the list came with, and other filters can come with another one.
    const isUntouched = by === order && order === orderFor(chosen);
    change(
      textOf(form.get('text')).trim(),
      queryOf(next.filters, next.chosen, isUntouched ? orderFor(next.chosen) : by),
    );
  };

  return (
    <>
      <form
        method="post"
        aria-label="Find"
        onSubmit={submit}
        className="grid items-end gap-4 sm:grid-cols-2 lg:grid-cols-3"
      >
        {/* The key brings the controls back to what is shown after Back and Clear. */}
        <div key={criteria} className="contents">
          <TextField
            name="text"
            label="Name"
            hint="The start of any word of the name."
            defaultValue={text}
            error={
              invalid ? searchMessage(invalid.errors.find(({ field }) => field === 'text')?.code ?? '') : undefined
            }
          />
          {/* Closed on a small screen, so that the results are in sight. What it has is sent all the same. */}
          <details open={isWide || undefined} className="sm:contents sm:details-content:contents">
            <summary className="min-h-11 cursor-pointer py-2 font-semibold sm:hidden">
              Filters and order{active > 0 && ` (${active.toString()} active)`}
            </summary>
            <div className="grid gap-4 pt-2 sm:contents">
              {filters.map(({ name, label, options }) => (
                <Select
                  key={name}
                  name={name}
                  label={label}
                  options={options}
                  defaultValue={chosen[name]}
                  emptyLabel={null}
                />
              ))}
              <Select name="order" label="Order" options={orders} defaultValue={order} emptyLabel={null} />
            </div>
          </details>
        </div>
        <div className="flex flex-wrap gap-3">
          <Button ref={apply} type="submit" variant="secondary">
            Apply
          </Button>
          {(text || query) && (
            <Button
              variant="secondary"
              onClick={() => {
                change('', '');
              }}
            >
              Clear
            </Button>
          )}
        </div>
      </form>
      <Results
        listKey={criteria}
        page={page}
        empty={
          text || query
            ? `No ${many} match ${inWords(text, filters, chosen)}. Clear the search to start again.`
            : nothing
        }
        note={page && noteFor?.(page, text !== '' || chosen.tier !== '')}
        notSearched={invalid !== null}
        loadPage={async (...args) => {
          const next = await loadPage(...args);
          return next.kind === 'invalidFields' ? { kind: 'error' } : next;
        }}
        one={one}
        many={many}
        renderItem={renderItem}
      />
      {!invalid && (
        <LoadStatus
          result={result?.kind === 'invalidFields' ? null : result}
          loading={`Loading the ${many}…`}
          error={`The ${many} could not be loaded.`}
          onRetry={reload}
        />
      )}
    </>
  );
}

const listed = new Intl.ListFormat('en');

const inWords = (text: string, filters: Filter[], chosen: Chosen) =>
  listed.format([
    ...(text ? [`the name “${text}”`] : []),
    ...filters.flatMap(({ name, label, options }) => {
      const option = options.find(({ code }) => code === chosen[name]);
      return option && option.code !== '' && option.code !== all
        ? [`the ${label.toLowerCase()} “${option.label}”`]
        : [];
    }),
  ]) || 'this search';

interface ResultsProps<T> extends Pick<Parameters<typeof PagedList<T>>[0], 'loadPage' | 'one' | 'many' | 'renderItem'> {
  /** Another one is another list. */
  listKey: string;
  page: ListPage<T> | null;
  empty: string;
  note: string | null | undefined;
  notSearched: boolean;
}

function Results<T>({ listKey, page, empty, note, notSearched, one, many, ...rest }: ResultsProps<T>) {
  const [more, setMore] = useState<{ of: ListPage<T>; count: number; hasMore: boolean } | null>(null);

  const summary = () => {
    if (!page) {
      return notSearched && 'Nothing was searched. Check the name.';
    }

    const { count, hasMore } = more?.of === page ? more : { count: page.items.length, hasMore: page.next !== null };
    if (count === 0) {
      return empty;
    }

    const noun = count === 1 && !hasMore ? one : many;
    // Files that were created since can make a list longer than its total.
    return hasMore && page.total !== null
      ? `${count.toString()} of ${Math.max(page.total, count + 1).toString()} ${noun} shown.`
      : `${count.toString()} ${noun} shown.`;
  };

  return (
    <>
      <p role="status">
        {summary()}
        {note && <span className="block">{note}</span>}
      </p>
      {page && page.items.length > 0 && (
        <PagedList
          {...rest}
          key={listKey}
          firstPage={page}
          one={one}
          many={many}
          onShown={(count, hasMore) => {
            setMore({ of: page, count, hasMore });
          }}
        />
      )}
    </>
  );
}
