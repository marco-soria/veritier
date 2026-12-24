import closedLists from './closedLists.json';

/** The wording of each code in closedLists.json. A .NET test compares that file with Domain, and labels.test.ts this one. */
export const labels = {
  status: {
    Draft: 'Draft',
    Submitted: 'Submitted',
    InformationRequested: 'Information requested',
    Approved: 'Approved',
    Rejected: 'Rejected',
    InReview: 'In review',
    Closed: 'Closed',
    Erased: 'Erased',
  },
  reviewCaseStatus: {
    Open: 'Open',
    InProgress: 'In progress',
    Dismissed: 'Dismissed',
    Escalated: 'Sent to a reviewer',
  },
  caseHits: { Strong: 'Strong hit', OnlyWeak: 'Only weak hits', None: 'No hits' },
  caseEnding: { NoCase: 'No case', Dismissed: 'Dismissed', Escalated: 'Sent to a reviewer' },
  decisionState: {
    Waiting: 'Waiting for a decision',
    Approved: 'Approved',
    Rejected: 'Rejected',
    InformationRequested: 'Information requested',
  },
  // Today counts as due.
  reviewStatus: {
    Overdue: 'Due or overdue',
    Within90Days: 'Due in the next 90 days',
    Later: 'Later',
    InReview: 'In review',
    NewHits: 'New hits',
  },
  reviewReason: {
    Due: 'The review is due',
    CircumstancesChanged: 'The circumstances of the customer changed',
    RequestedEarly: 'The review was asked for early',
    NewScreeningList: 'There is a new screening list',
  },
  closureReason: {
    CustomerRequest: 'The customer asked for it',
    NoAnswer: 'The customer never answered',
    EndedByUs: 'We ended it',
  },
  erasureBasis: {
    RejectedPeriodOver: 'The period after the rejection was over',
    ClosedPeriodOver: 'The period after the end of the relationship was over',
    DraftPeriodOver: 'The draft had not changed for the whole period',
    DraftOnRequest: 'The customer asked for it while the file was a draft',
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
  // Since the approval of the file.
  hitNovelty: {
    Known: 'Known since the approval',
    NewEntry: 'New entry: it was not on the list of the approval',
    ChangedEntry: 'Changed entry: it is not as it was on the list of the approval',
    UnchangedEntry: 'The same entry, which was no hit at the approval',
  },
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
  auditAction: {
    CustomerFileCreated: 'Created',
    CustomerFileEdited: 'Edited',
    ScreeningListPublished: 'Screening list published',
    CustomerFileSubmitted: 'Submitted',
    ReviewCaseOpened: 'Case opened',
    ReviewCaseStarted: 'Case started',
    ReviewCaseFinished: 'Case finished',
    CustomerFileApproved: 'Approved',
    CustomerFileRejected: 'Rejected',
    InformationRequested: 'Information requested',
    ReviewStarted: 'Review started',
    ApprovedFileScreened: 'Compared with a new list',
    CustomerFileClosed: 'Relationship ended',
    CustomerFileErased: 'Data erased',
  },
  auditCheckGroup: {
    StoredValues: 'Stored values',
    Chain: 'Chain of entries',
    Assessments: 'Screening and scores',
    Cases: 'Cases',
    Decisions: 'Decisions',
    Reviews: 'Reviews',
    Comparisons: 'Comparisons with new lists',
    Closures: 'Ended relationships',
    Erasures: 'Erased files',
    FileStates: 'State of the files',
    Preparers: 'Who prepared the files',
    FourEyes: 'Four eyes',
    Head: 'Kept head',
  },
  auditFailure: {
    unreadable_value: 'A stored value cannot be read. It was changed, or written by a newer release.',
    chain_broken: 'This entry does not follow the one before it. An entry was removed, added or moved.',
    entry_changed: 'This entry was changed after it was written.',
    unexpected_evidence: 'This entry has a hash of evidence, but its action has none.',
    run_missing: 'The screening behind an assessment is missing.',
    list_missing: 'A screening list that was used is missing.',
    assessment_changed: 'A screening or a score is not the one that was submitted.',
    submission_unmatched: 'No stored assessment fits this submission.',
    tier_copy_differs: 'The tier or the points of the file are not those of its assessment.',
    assessment_missing: 'An assessment is missing.',
    case_missing: 'A submission needed a case and has none.',
    case_not_needed: 'There is a case that the submission did not need.',
    case_moved: 'The case belongs to another file than its assessment.',
    case_deleted: 'The case is in the trail, but it is not stored any more.',
    case_changed: 'The case is not as it was when it was finished.',
    case_end_unmatched: 'No stored case fits this finished case.',
    case_state_differs: 'The status of the case is not the last one in the trail.',
    case_opening_differs: 'The trail does not have the opening of the case as it is stored.',
    case_start_differs: 'The trail does not have the start of the case as it is stored.',
    case_end_differs: 'The trail does not have the end of the case as it is stored.',
    case_outcome_differs: 'The outcome of the case is not the one in the trail.',
    decision_changed: 'A decision is not as it was when it was taken.',
    decision_unmatched: 'No stored decision fits this entry.',
    decider_differs: 'The person or the time of a decision is not the one in the trail.',
    review_changed: 'A review is not as it was when it was started.',
    review_unmatched: 'No stored review fits this entry.',
    starter_differs: 'The person or the time of the start of a review is not the one in the trail.',
    comparison_changed: 'A comparison with a list is not as it was when it was saved.',
    comparison_unmatched: 'No stored comparison fits this entry.',
    comparer_differs: 'The person or the time of a comparison is not the one in the trail.',
    closure_changed: 'The end of a relationship is not as it was when it was saved.',
    closure_unmatched: 'No stored end of a relationship fits this entry.',
    closer_differs: 'The person or the time of the end of a relationship is not the one in the trail.',
    erasure_changed: 'The record of an erasure is not as it was when it was saved.',
    erasure_unmatched: 'No stored record fits this erasure.',
    eraser_differs: 'The person or the time of an erasure is not the one in the trail.',
    erasure_counts_differ: 'The record of an erasure does not count what the trail says that the file had.',
    erased_rows_left: 'The file was erased, but rows about the customer are stored.',
    erased_values_left: 'The file was erased, but it has values again.',
    erasure_missing: 'The file has no values, and nothing says that it was erased.',
    file_missing: 'The file is in the trail, but it is not stored any more.',
    file_state_differs: 'The status of the file is not the last one in the trail.',
    next_review_differs: 'The next review date is not the one that the last decision gave.',
    update_time_differs:
      'The time of the last change is not the one in the trail. The period until the erasure would start on another day.',
    preparers_differ: 'The people who prepared the file are not those in the trail.',
    submission_differs: 'The person or the time of the submission is not the one in the trail.',
    four_eyes_broken: 'Somebody decided on a file that they had prepared or worked on.',
    four_eyes_unproven:
      'It cannot be shown which file this case belonged to, so nobody can prove who was allowed to decide on it.',
    head_changed: 'The entry of the kept head is there, but it is not the same one.',
    head_missing: 'The entry of the kept head is not in the trail any more. Entries were removed.',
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
