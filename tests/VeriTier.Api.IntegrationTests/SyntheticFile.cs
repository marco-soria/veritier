using System.Text.Json.Nodes;

namespace VeriTier.Api.IntegrationTests;

internal static class SyntheticFile
{
    /// <summary>A valid request body. Without a version it creates; a null number is left out.</summary>
    public static JsonObject Body(string? number = "ZZ123456", int? version = null, string givenName = "Zyxwina")
    {
        var body = new JsonObject
        {
            ["givenName"] = givenName,
            ["familyName"] = "Testperson",
            ["dateOfBirth"] = "1990-02-03",
            ["nationality"] = "PE",
            ["countryOfResidence"] = "BR",
            ["documentType"] = "Passport",
            ["documentIssuingCountry"] = "PE",
            ["occupation"] = "Retired",
            ["expectedMonthlyVolumeUsd"] = "Under1000",
            ["sourceOfFunds"] = "Pension",
            ["isPoliticallyExposed"] = false,
        };
        if (number is not null)
        {
            body["documentNumber"] = number;
        }

        if (version is not null)
        {
            body["version"] = version;
        }

        return body;
    }
}
