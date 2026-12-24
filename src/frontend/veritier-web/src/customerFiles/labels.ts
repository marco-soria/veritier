import closedLists from './closedLists.json';

/** The wording of each code in closedLists.json. A .NET test compares that file with Domain, and labels.test.ts this one. */
export const labels = {
  status: {
    Draft: 'Draft',
    Submitted: 'Submitted',
    InformationRequested: 'Information requested',
    Approved: 'Approved',
    Rejected: 'Rejected',
  },
  reviewCaseStatus: {
    Open: 'Open',
    InProgress: 'In progress',
    Dismissed: 'Dismissed',
    Escalated: 'Sent to a reviewer',
  },
  hitFinding: {
    FalsePositive: 'Another person (false positive)',
    ConfirmedMatch: 'The same person (confirmed match)',
    Unclear: 'Unclear',
  },
  falsePositiveReason: {
    DifferentName: 'Different name',
    DifferentDateOfBirth: 'Different date of birth',
    DifferentNationality: 'Different nationality',
  },
  decisionKind: { Approve: 'Approve', Reject: 'Reject', RequestInformation: 'Request information' },
  decisionReason: {
    ConfirmedSanctionsMatch: 'Confirmed match on a sanctions list',
    RiskTooHigh: 'The risk is too high',
    InformationNotReliable: 'The information is not reliable',
    Identity: 'Identity details',
    Document: 'Identity document',
    Residence: 'Residence',
    OccupationAndFunds: 'Occupation and funds',
  },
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
  hitStrength: { Weak: 'Weak hit', Strong: 'Strong hit' },
  dueDiligenceTier: { Simplified: 'Simplified', Standard: 'Standard', Enhanced: 'Enhanced' },
  riskFactor: {
    Occupation: 'Occupation',
    ExpectedMonthlyVolume: 'Expected monthly volume (USD)',
    SourceOfFunds: 'Source of funds',
    VolumeDoesNotFitOccupation: 'Volume does not fit the occupation',
    CountryRisk: 'Country risk',
    LivesOutsideNationality: 'Lives outside the country of nationality',
    PoliticallyExposed: 'Declared politically exposed',
    Screening: 'Screening',
  },
  countryRisk: { Standard: 'Standard', Increased: 'Increased', High: 'High' },
  countryField: {
    Nationality: 'nationality',
    CountryOfResidence: 'country of residence',
    DocumentIssuingCountry: 'issuing country',
  },
  screeningOutcome: { NoHit: 'No hits', OnlyWeakHits: 'Only weak hits', StrongHit: 'A strong hit' },
  yesOrNo: { No: 'No', Yes: 'Yes' },
  tierRule: {
    DeclaredPep: 'The customer declared that they are a politically exposed person.',
    HighRiskCountry: 'One of the countries of the file has a high risk.',
    StrongHit: 'There is a strong hit on the screening list.',
    WeakHit: 'There is a weak hit on the screening list.',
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

/** The list that the values of each risk factor come from. */
const valueLists = new Map<string, ListName>([
  ['Occupation', 'occupation'],
  ['ExpectedMonthlyVolume', 'expectedMonthlyVolumeUsd'],
  ['SourceOfFunds', 'sourceOfFunds'],
  ['VolumeDoesNotFitOccupation', 'yesOrNo'],
  ['CountryRisk', 'countryRisk'],
  ['LivesOutsideNationality', 'yesOrNo'],
  ['PoliticallyExposed', 'yesOrNo'],
  ['Screening', 'screeningOutcome'],
]);

export function valueLabel(factor: string, value: string): string {
  const list = valueLists.get(factor);
  return list ? labelFor(list, value) : unknown;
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
