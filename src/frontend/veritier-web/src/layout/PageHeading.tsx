import { useEffect, useRef } from 'react';

const siteTitle = 'VeriTier';

interface PageHeadingProps {
  children: string;
  /** Needed when the heading has personal data: the browser keeps titles in its history. */
  title?: string;
}

/** The page's only h1. It takes the focus when the page changes, but not on the first load. */
export function PageHeading({ children, title = children }: PageHeadingProps) {
  const heading = useRef<HTMLHeadingElement>(null);

  useEffect(() => {
    const fullTitle = `${title} · ${siteTitle}`;
    // index.html starts with the bare site title.
    const pageChanged = document.title !== siteTitle && document.title !== fullTitle;
    document.title = fullTitle;
    if (pageChanged) {
      heading.current?.focus();
    }
  }, [title]);

  return (
    <h1 ref={heading} tabIndex={-1}>
      {children}
    </h1>
  );
}
