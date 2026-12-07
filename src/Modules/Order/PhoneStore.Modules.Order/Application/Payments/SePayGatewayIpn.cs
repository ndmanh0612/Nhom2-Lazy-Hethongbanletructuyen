using System.Text.Json.Serialization;

namespace PhoneStore.Modules.Order.Application.Payments;

public sealed class SePayGatewayIpn
{
    [JsonPropertyName("timestamp")] public long Timestamp { get; set; }
    [JsonPropertyName("notification_type")] public string? NotificationType { get; set; }
    [JsonPropertyName("order")] public SePayGatewayOrder? Order { get; set; }
    [JsonPropertyName("transaction")] public SePayGatewayTransaction? Transaction { get; set; }
}

public sealed class SePayGatewayOrder
{
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("order_status")] public string? Status { get; set; }
    [JsonPropertyName("order_currency")] public string? Currency { get; set; }
    [JsonPropertyName("order_amount")] public string? Amount { get; set; }
    [JsonPropertyName("order_invoice_number")] public string? InvoiceNumber { get; set; }
}

public sealed class SePayGatewayTransaction
{
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("payment_method")] public string? PaymentMethod { get; set; }
    [JsonPropertyName("transaction_id")] public string? TransactionId { get; set; }
    [JsonPropertyName("transaction_type")] public string? Type { get; set; }
    [JsonPropertyName("transaction_status")] public string? Status { get; set; }
    [JsonPropertyName("transaction_amount")] public string? Amount { get; set; }
    [JsonPropertyName("transaction_currency")] public string? Currency { get; set; }
}
