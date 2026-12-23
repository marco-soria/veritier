using VeriTier.Domain;
using VeriTier.Domain.CustomerFiles;
using VeriTier.Domain.Screening;

namespace VeriTier.UnitTests;

/// <summary>Files and lists for the tests of screening, scoring and submission. Every name is invented.</summary>
internal static class SyntheticCustomer
{
    public static readonly DateTimeOffset Now = new(2026, 12, 23, 10, 0, 0, TimeSpan.Zero);

    public static readonly Actor Analyst = new(new Guid("00000000-0000-4000-8000-0000000000a1"), [Role.Analyst]);

    /// <summary>Born on 3 February 1990. Scores 0 points in every factor unless something is changed.</summary>
    public static CustomerFile File(
        Occupation occupation = Occupation.Retired,
        MonthlyVolume volume = MonthlyVolume.Under1000,
        SourceOfFunds funds = SourceOfFunds.Pension,
        bool pep = false,
        string nationality = "PE",
        string residence = "PE",
        string issuingCountry = "PE",
        string id = "00000000-0000-4000-8000-0000000000f1") => CustomerFile.Create(
            new Guid(id),
            new PersonalDetails(
                PersonName.FromStored("Zorvan"), PersonName.FromStored("Quillmar"), new DateOnly(1990, 2, 3),
                Country.FromStored(nationality), Country.FromStored(residence)),
            new IdentityDocument(DocumentType.Passport, Country.FromStored(issuingCountry), new byte[32], "3456"),
            new DeclaredRiskData(occupation, volume, funds, pep),
            Analyst,
            Now);

    /// <summary>A list whose entries give the customer this many hits of each strength.</summary>
    public static ScreeningListVersion List(int strong = 0, int weak = 0) => ScreeningListVersion.Publish(
        new Guid("00000000-0000-4000-8000-0000000000b1"),
        7,
        "test",
        new DateOnly(2026, 12, 1),
        [
            ScreeningEntry.Create("NONE-1", "Pep", "Belmira Tostrevo", [], null, []),
            .. Enumerable.Range(1, strong).Select(number =>
                ScreeningEntry.Create($"STRONG-{number}", "Sanctions", "Hadrik Lunde", ["Zorvan Quillmar"], "1990-02-03", [])),
            .. Enumerable.Range(1, weak).Select(number =>
                ScreeningEntry.Create($"WEAK-{number}", "Pep", "Zorvan Quillmar", [], "1980-01-01", [])),
        ],
        Now);

    public static ScreeningRun Run(CustomerFile file, int strong = 0, int weak = 0) =>
        ScreeningRun.Screen(new Guid("00000000-0000-4000-8000-0000000000c1"), file, List(strong, weak), Now);
}
