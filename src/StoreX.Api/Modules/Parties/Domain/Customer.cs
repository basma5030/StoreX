using StoreX.Api.Modules.Accounting.Contracts;

namespace StoreX.Api.Modules.Parties.Domain;

public sealed class Customer : Party
{
    public override PartyType PartyType => PartyType.Customer;

    private Customer() { }

    public Customer(
        string code,
        string name,
        string? phone = null,
        string? email = null,
        string? address = null,
        string? taxNumber = null,
        decimal creditLimit = 0m,
        string? notes = null)
        : base(code, name, phone, email, address, taxNumber, creditLimit, notes)
    {
    }
}
