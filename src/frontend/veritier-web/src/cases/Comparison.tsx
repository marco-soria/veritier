import type { ReactNode } from 'react';
import type { ReviewCase, ReviewCaseHit } from '../api/cases.ts';
import { formatDate } from '../customerFiles/dates.ts';
import { countryName, labelFor } from '../customerFiles/labels.ts';

const notOnTheList = 'Not on the list';
const cellClass = 'py-2 pr-3 text-left align-top wrap-anywhere last:pr-0';

interface ComparisonProps {
  customer: ReviewCase['customer'];
  hit: ReviewCaseHit;
}

/** The customer and the entry side by side, or the entry alone when the api does not send the customer. The result is in words, beside the name of the value. */
export function Comparison({ customer, hit }: ComparisonProps) {
  return (
    <>
      <h3 className="font-semibold">
        {hit.reference}: {labelFor('hitStrength', hit.strength)}, {labelFor('screeningEntryKind', hit.kind)}
      </h3>
      <table className="w-full table-fixed border-collapse border-y border-line">
        <caption className="sr-only">The customer and {hit.reference}</caption>
        <thead>
          <tr className="text-ink-muted">
            {['Value', ...(customer ? ['Customer'] : []), 'List entry'].map((name) => (
              <th key={name} scope="col" className={`${cellClass} font-normal`}>
                {name}
              </th>
            ))}
          </tr>
        </thead>
        <tbody>
          <Row
            name="Name"
            result={`${hit.sameName ? 'Same, score' : 'Score'} ${hit.score.toFixed(4)}`}
            customer={customer && `${customer.givenName} ${customer.familyName}`}
            entry={
              <>
                {hit.name}
                {!hit.isMainName && <span className="block text-ink-muted">Another name of the entry</span>}
              </>
            }
          />
          <Row
            name="Date of birth"
            result={resultOf(hit.dateOfBirth !== null, hit.sameDateOfBirth)}
            customer={customer && formatDate(customer.dateOfBirth)}
            entry={hit.dateOfBirth === null ? notOnTheList : formatDate(hit.dateOfBirth)}
          />
          <Row
            name="Nationality"
            result={resultOf(hit.nationalities.length > 0, hit.sameNationality)}
            customer={customer && countryName(customer.nationality)}
            entry={hit.nationalities.length === 0 ? notOnTheList : hit.nationalities.map(countryName).join(', ')}
          />
        </tbody>
      </table>
    </>
  );
}

/** Nothing to compare is not a difference. */
const resultOf = (isOnTheList: boolean, isSame: boolean) =>
  !isOnTheList ? 'Cannot be compared' : isSame ? 'Same' : 'Different';

function Row({ name, result, customer, entry }: Record<'name' | 'result' | 'customer' | 'entry', ReactNode>) {
  return (
    <tr className="border-t border-line">
      <th scope="row" className={`${cellClass} font-normal`}>
        {name}
        <strong className="block">{result}</strong>
      </th>
      {customer !== null && <td className={cellClass}>{customer}</td>}
      <td className={cellClass}>{entry}</td>
    </tr>
  );
}
