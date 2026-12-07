namespace PhoneStore.Modules.Order.Application.DTOs;

public record ConfirmBankTransferRequest(long Amount, string BankTransactionId);
public record SePayCheckoutDto(string ActionUrl, IReadOnlyDictionary<string, string> Fields);

public record OrderPaymentDto(long OrderId, string OrderNumber, string OrderStatus, string PaymentMethod,
    string PaymentStatus, long Amount, long? CollectedAmount, DateTimeOffset? CollectedAt,
    string? TransferReference, string? BankName, string? BankBin, string? AccountNumber, string? AccountName,
    string? QrImageDataUrl, string ConfirmationMode, IReadOnlyList<PaymentReceiptDto> Receipts);

public record PaymentReceiptDto(string Kind, string BankTransactionId, long Amount, long ConfirmedBy,
    DateTimeOffset ConfirmedAt, bool AutomaticallyConfirmed);
