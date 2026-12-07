namespace PhoneStore.Modules.Order.Domain.Entities;

/// <summary>Immutable reconciliation receipt; a bank transaction can be used only once across all orders/refunds.</summary>
public sealed class BankTransferReceipt
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public long OrderId { get; private set; }
    public string Kind { get; private set; } = "";
    public string BankTransactionId { get; private set; } = "";
    public long Amount { get; private set; }
    public long ConfirmedBy { get; private set; }
    public DateTimeOffset ConfirmedAt { get; private set; } = DateTimeOffset.UtcNow;

    private BankTransferReceipt() { }
    public static BankTransferReceipt Create(long orderId, string kind, string bankTransactionId, long amount, long actorId)
        => new() { OrderId = orderId, Kind = kind, BankTransactionId = bankTransactionId, Amount = amount, ConfirmedBy = actorId };
}
