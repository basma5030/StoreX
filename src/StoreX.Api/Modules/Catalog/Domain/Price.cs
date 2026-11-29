using StoreX.Api.Shared;

namespace StoreX.Api.Modules.Catalog.Domain;

public sealed class Price : AuditableEntity
{
    public Guid ItemId { get; private set; }
    public decimal Amount { get; private set; }
    public DateTime ValidFromUtc { get; private set; }
    public DateTime? ValidToUtc { get; private set; }

    private Price() { }

    public Price(Guid itemId, decimal amount, DateTime validFromUtc)
    {
        if (itemId == Guid.Empty)
            throw new ArgumentException("Item ID cannot be empty.", nameof(itemId));

        if (amount <= 0)
            throw new ArgumentException("Price must be greater than zero.", nameof(amount));

        ItemId = itemId;
        Amount = amount;
        ValidFromUtc = validFromUtc;
    }

    public void Close(DateTime validToUtc)
    {
        if (ValidToUtc.HasValue)
            throw new InvalidOperationException("This price has already been closed.");

        if (validToUtc <= ValidFromUtc)
            throw new ArgumentException("ValidTo must be after ValidFrom.", nameof(validToUtc));

        ValidToUtc = validToUtc;
    }
}
