/** The letters VT, as in public/favicon.svg. The viewBox is cropped to them, so they are as tall as capitals. */
export function Monogram() {
  return (
    // The attribute is for browsers without the cap unit.
    <svg
      aria-hidden="true"
      viewBox="4.5 8 23.5 16"
      height="0.7em"
      className="h-[1cap] w-auto shrink-0"
      fill="currentColor"
    >
      <path d="M4.5 8H7.8L10.5 18.8L13.2 8H16.5L12.2 24H8.8Z" />
      <path d="M18 8H28V11H24.5V24H21.5V11H18Z" />
    </svg>
  );
}
