import { useEffect, useRef } from 'react';

const siteTitle = 'VeriTier';

/** The page's only h1. It takes the focus when the page changes, but not on the first load. */
export function PageHeading({ children }: { children: string }) {
  const heading = useRef<HTMLHeadingElement>(null);

  useEffect(() => {
    const title = `${children} · ${siteTitle}`;
    // index.html starts with the bare site title.
    const pageChanged = document.title !== siteTitle && document.title !== title;
    document.title = title;
    if (pageChanged) {
      heading.current?.focus();
    }
  }, [children]);

  return (
    <h1 ref={heading} tabIndex={-1}>
      {children}
    </h1>
  );
}
