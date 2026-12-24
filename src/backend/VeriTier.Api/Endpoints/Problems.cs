using Microsoft.AspNetCore.Http.HttpResults;
using VeriTier.Domain;

namespace VeriTier.Api.Endpoints;

/// <summary>The response for each expected failure.</summary>
internal static class Problems
{
    // Codes and ids only: a failure never repeats a submitted value.
    public static ProblemHttpResult From(Failure failure) => failure switch
    {
        InvalidFields invalid => Problem(
            StatusCodes.Status400BadRequest, "Some fields are not valid.", "invalid_fields", ("errors", invalid.Errors)),
        CustomerFileNotFound => Problem(StatusCodes.Status404NotFound, "The customer file does not exist.", "customer_file_not_found"),
        StaleVersion => Problem(
            StatusCodes.Status409Conflict, "It changed since it was read.", "stale_version"),
        NotADraft => Problem(StatusCodes.Status409Conflict, "The customer file cannot be changed in its state.", "not_a_draft"),
        NoScreeningList => Problem(
            StatusCodes.Status409Conflict, "No screening list is published yet.", "no_screening_list"),
        AssessmentNotFound => Problem(
            StatusCodes.Status404NotFound, "The customer file has no assessment.", "assessment_not_found"),
        CaseNotFound => Problem(StatusCodes.Status404NotFound, "The case does not exist.", "case_not_found"),
        CaseNotOpen => Problem(StatusCodes.Status409Conflict, "The case is not open.", "case_not_open"),
        CaseNotInProgress => Problem(
            StatusCodes.Status409Conflict, "The case is not in progress.", "case_not_in_progress"),
        NotSubmitted => Problem(
            StatusCodes.Status409Conflict, "The customer file is not waiting for a decision.", "not_submitted"),
        NotApproved => Problem(StatusCodes.Status409Conflict, "The customer file is not approved.", "not_approved"),
        NotClosable => Problem(
            StatusCodes.Status409Conflict, "The relationship with the customer cannot end in this state.", "not_closable"),
        NotErasable => Problem(
            StatusCodes.Status409Conflict, "The customer file cannot be erased now.", "not_erasable"),
        TrailMismatch => Problem(
            StatusCodes.Status409Conflict, "The customer file does not agree with the audit trail, so nothing was erased.", "trail_mismatch"),
        NotAdmin => Problem(StatusCodes.Status403Forbidden, "Only an admin can do this.", "not_admin"),
        CaseNotFinished => Problem(
            StatusCodes.Status409Conflict, "The case of the customer file is not finished.", "case_not_finished"),
        ReadOnlyUser => Problem(StatusCodes.Status403Forbidden, "Only an analyst or a reviewer can do this.", "read_only"),
        PreparedByYou => Problem(
            StatusCodes.Status403Forbidden, "Whoever prepared the customer file cannot decide on it.", "prepared_by_you"),
        WorkedByYou => Problem(
            StatusCodes.Status403Forbidden, "Whoever worked on a case of the customer file cannot decide on it.", "worked_by_you"),
        NeedsReviewer => Problem(StatusCodes.Status403Forbidden, "Only a reviewer can decide on this customer file.", "needs_reviewer"),
        SanctionsMatch => Problem(
            StatusCodes.Status409Conflict, "A confirmed sanctions match can only be rejected.", "sanctions_match"),
        DuplicateDocument duplicate => Problem(
            StatusCodes.Status409Conflict,
            "Another customer file has this document.",
            "duplicate_document",
            ("existingId", duplicate.ExistingId)),
        ScreeningListNotFound => Problem(
            StatusCodes.Status404NotFound, "The screening list does not exist.", "screening_list_not_found"),
        EditionAlreadyPublished published => Problem(
            StatusCodes.Status409Conflict,
            "This edition is already published.",
            "edition_already_published",
            ("existingId", published.ExistingId)),
        EditionChanged => Problem(
            StatusCodes.Status409Conflict, "The available edition is another one.", "edition_changed"),
        ListChanged => Problem(
            StatusCodes.Status409Conflict, "Another list version is active now.", "list_changed"),
        CheckRunning => Problem(
            StatusCodes.Status409Conflict, "Another check of the audit trail is running.", "check_running"),
        _ => throw new InvalidOperationException($"No response for the failure {failure.GetType().Name}."),
    };

    /// <summary>The same code for a query that explains a refusal.</summary>
    public static string CodeOf(Failure failure) => (string)From(failure).ProblemDetails.Extensions["code"]!;

    private static ProblemHttpResult Problem(int status, string title, string code, params (string Key, object? Value)[] extensions) =>
        TypedResults.Problem(statusCode: status, title: title, extensions:
            [new("code", code), .. extensions.Select(item => KeyValuePair.Create(item.Key, item.Value))]);
}
