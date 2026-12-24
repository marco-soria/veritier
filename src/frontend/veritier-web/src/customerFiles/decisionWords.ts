/** Why a user cannot decide, by the code of the api. */
const refusals = new Map([
  ['not_submitted', 'The file does not wait for a decision.'],
  ['case_not_finished', 'The case of this file has to be finished first.'],
  ['read_only', 'Your account can only read. An analyst or a reviewer decides.'],
  [
    'prepared_by_you',
    'You created, edited or submitted this file or started a review of it, so somebody else has to decide.',
  ],
  ['worked_by_you', 'You worked on a case of this file, so somebody else has to decide.'],
  ['needs_reviewer', 'The tier is Enhanced or the case was sent to a reviewer, so a reviewer has to decide.'],
  ['sanctions_match', 'A match on a sanctions list was confirmed, so the file can only be rejected.'],
]);

export const refusalInWords = (code: string): string => refusals.get(code) ?? 'You cannot take this decision now.';

/** The state that a decision gives the file. */
const states = new Map([
  ['Approve', 'Approved'],
  ['Reject', 'Rejected'],
  ['RequestInformation', 'InformationRequested'],
]);

export const stateAfter = (kind: string): string => states.get(kind) ?? '';
