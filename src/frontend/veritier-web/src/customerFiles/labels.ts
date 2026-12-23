import closedLists from './closedLists.json';

/** The wording of each code in closedLists.json. A .NET test compares that file with Domain, and labels.test.ts this one. */
export const labels = {
  status: { Draft: 'Draft', Submitted: 'Submitted' },
  documentType: { Passport: 'Passport', NationalId: 'National identity card', ResidencePermit: 'Residence permit' },
  occupation: {
    Salaried: 'Salaried employee',
    PublicSector: 'Public sector employee',
    SelfEmployed: 'Self-employed',
    BusinessOwner: 'Business owner',
    CashIntensiveTrade: 'Cash-intensive trade',
    Student: 'Student',
    Retired: 'Retired',
    NotEmployed: 'Not employed',
  },
  expectedMonthlyVolumeUsd: {
    Under1000: 'Under 1,000',
    From1000To4999: '1,000 to 4,999',
    From5000To19999: '5,000 to 19,999',
    From20000: '20,000 or more',
  },
  sourceOfFunds: {
    Salary: 'Salary',
    BusinessIncome: 'Business income',
    Savings: 'Savings',
    Investments: 'Investments',
    Pension: 'Pension',
    FamilySupport: 'Family support',
    Inheritance: 'Inheritance',
    PropertySale: 'Sale of property',
  },
  screeningEntryKind: { Sanctions: 'Sanctions', Pep: 'Politically exposed person' },
} satisfies Record<string, Record<string, string>>;

export type ListName = keyof typeof labels;

const unknown = 'Unknown';

/** A code that the SPA does not know is never shown as it came. */
export function labelFor(list: ListName, code: string): string {
  const names: Record<string, string> = labels[list];
  return Object.hasOwn(names, code) ? (names[code] ?? unknown) : unknown;
}

const countryNames = new Intl.DisplayNames('en', { type: 'region' });

/** Codes for private use, which the browser cannot name. */
const inventedCountries = new Map([
  ['XV', 'Kelvaria (invented)'],
  ['XY', 'Zefronia (invented)'],
]);

export const countryName = (code: string): string =>
  closedLists.countries.includes(code) ? (inventedCountries.get(code) ?? countryNames.of(code) ?? unknown) : unknown;

export interface Option {
  code: string;
  label: string;
}

/** In the order of Domain. */
export const optionsFor = (list: ListName): Option[] =>
  closedLists[list].map((code) => ({ code, label: labelFor(list, code) }));

export const countryOptions: Option[] = closedLists.countries
  .map((code) => ({ code, label: countryName(code) }))
  .sort((one, other) => one.label.localeCompare(other.label, 'en'));
