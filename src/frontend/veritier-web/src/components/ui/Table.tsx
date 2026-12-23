import type { ReactNode } from 'react';

interface TableProps {
  caption: string;
  head: string[];
  rows: { key: string; cells: ReactNode[] }[];
  /** The last row, for a total. */
  foot?: ReactNode[];
}

const cellClass = 'py-2 pr-4 text-left align-top wrap-break-word last:pr-0 last:text-right';

/** A small table. The first cell of a row names it, and the last column is on the right. */
export function Table({ caption, head, rows, foot }: TableProps) {
  return (
    <table className="w-full border-collapse border-y border-line">
      <caption className="pb-2 text-left font-semibold">{caption}</caption>
      <thead>
        <tr className="text-ink-muted">
          {head.map((name) => (
            <th key={name} scope="col" className={`${cellClass} font-normal`}>
              {name}
            </th>
          ))}
        </tr>
      </thead>
      <tbody>
        {rows.map(({ key, cells }) => (
          <Row key={key} cells={cells} />
        ))}
      </tbody>
      {foot && (
        <tfoot>
          <Row cells={foot} weight="font-semibold" />
        </tfoot>
      )}
    </table>
  );
}

function Row({ cells: [name, ...others], weight = 'font-normal' }: { cells: ReactNode[]; weight?: string }) {
  return (
    <tr className="border-t border-line">
      <th scope="row" className={`${cellClass} ${weight}`}>
        {name}
      </th>
      {others.map((cell, index) => (
        <td key={index} className={`${cellClass} ${weight}`}>
          {cell}
        </td>
      ))}
    </tr>
  );
}
