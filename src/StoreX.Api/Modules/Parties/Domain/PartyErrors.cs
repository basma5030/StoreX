using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Parties.Domain;

public static class PartyErrors
{
    public const string NotFoundCode = "Parties.Party.NotFound";
    public const string DuplicateCodeCode = "Parties.Party.DuplicateCode";
    public const string ValidationCode = "Parties.Party.Validation";
    public const string AlreadyArchivedCode = "Parties.Party.AlreadyArchived";
    public const string NotArchivedCode = "Parties.Party.NotArchived";
    public const string ArchivedCode = "Parties.Party.Archived";

    public static readonly Error NotFound =
        new(NotFoundCode, "Party was not found.");

    public static readonly Error DuplicateCode =
        new(DuplicateCodeCode, "A party with this code already exists.");

    public static readonly Error AlreadyArchived =
        new(AlreadyArchivedCode, "The party is already archived.");

    public static readonly Error NotArchived =
        new(NotArchivedCode, "The party is not archived.");

    public static readonly Error Archived =
        new(ArchivedCode, "An archived party cannot be changed. Restore it first.");

    public static Error Validation(string description) =>
        new(ValidationCode, description);
}
