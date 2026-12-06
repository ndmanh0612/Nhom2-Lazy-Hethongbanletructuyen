using FluentAssertions;
using PhoneStore.BuildingBlocks.Exceptions;
using PhoneStore.Modules.Order.Application.Payments;
using PhoneStore.Modules.Order.Domain.Entities;
using PhoneStore.Modules.Order.Domain.Enums;
using Xunit;
using OrderEntity = PhoneStore.Modules.Order.Domain.Entities.Order;

namespace PhoneStore.UnitTests;

public class QrPaymentTests
{
    [Fact]
    public void Payload_contains_exact_bank_amount_reference_and_reference_crc()
    {
        // CRC fixture independently calculated with Python binascii.crc_hqx(initial=0xFFFF).
        var payload = VietQrGenerator.BuildPayload("970422", "0123456789", 1530000, "PS12345");
        payload.Should().Be("00020101021238540010A00000072701240006970422011001234567890208QRIBFTTA5303704540715300005802VN62110807PS1234563044248");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(10_000_000_000_000)]
    public void Invalid_amount_is_not_encoded(long amount) =>
        Assert.Throws<ArgumentOutOfRangeException>(() => VietQrGenerator.BuildPayload("970422", "0123456789", amount, "PS12345"));

    [Theory]
    [InlineData("PS 123")]
    [InlineData("ĐƠN123")]
    [InlineData("")]
    [InlineData("PS123456789012345678901234567890")]
    public void Invalid_reference_is_not_encoded(string reference) =>
        Assert.Throws<ArgumentException>(() => VietQrGenerator.BuildPayload("970422", "0123456789", 1000, reference));

    [Fact]
    public void Png_is_generated_locally()
    {
        var data = VietQrGenerator.CreatePngDataUrl("970422", "0123456789", 1530000, "PS12345");
        data.Should().StartWith("data:image/png;base64,");
        Convert.FromBase64String(data.Split(',')[1]).Take(8).Should().Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 });
    }

    [Fact]
    public void Unpaid_qr_cannot_be_confirmed_or_delivered()
    {
        var order = CreateQr();
        Assert.Throws<ConflictException>(() => order.Confirm(null));
        Assert.Throws<ConflictException>(() => order.ChangeStatus(OrderStatus.SHIPPING));
        order.PaymentStatus.Should().Be(PaymentStatus.UNPAID);
    }

    [Fact]
    public void Qr_payment_requires_exact_total_and_delivery_cannot_collect_cod_again()
    {
        var order = CreateQr();
        Assert.Throws<ValidationException>(() => order.ConfirmBankTransfer(order.TotalAmount - 1));
        Assert.Throws<ValidationException>(() => order.ConfirmBankTransfer(order.TotalAmount + 1));
        order.ConfirmBankTransfer(order.TotalAmount);
        var paidAt = order.CollectedAt;
        order.Confirm(null);
        order.Ship("Test", "TRACK", null);
        Assert.Throws<ValidationException>(() => order.Deliver(order.TotalAmount, null));
        order.Deliver(0, null);
        order.PaymentStatus.Should().Be(PaymentStatus.PAID);
        order.Status.Should().Be(OrderStatus.DELIVERED);
        order.CollectedAt.Should().Be(paidAt);
        order.CollectedAmount.Should().Be(order.TotalAmount);
    }

    [Fact]
    public void Cancelling_paid_qr_requires_full_refund_reconciliation()
    {
        var order = CreateQr();
        order.ConfirmBankTransfer(order.TotalAmount);
        order.Cancel("Test");
        order.PaymentStatus.Should().Be(PaymentStatus.REFUND_PENDING);
        Assert.Throws<ValidationException>(() => order.ConfirmBankRefund(order.TotalAmount - 1));
        order.ConfirmBankRefund(order.TotalAmount);
        order.PaymentStatus.Should().Be(PaymentStatus.REFUNDED);
        Assert.Throws<ConflictException>(() => order.ConfirmBankRefund(order.TotalAmount));
    }

    [Fact]
    public void Failed_delivery_of_paid_qr_also_requires_refund()
    {
        var order = CreateQr();
        order.ConfirmBankTransfer(order.TotalAmount);
        order.Confirm(null);
        order.Ship("Test", "TRACK", null);
        order.MarkDeliveryFailed("Failed", true);
        order.PaymentStatus.Should().Be(PaymentStatus.REFUND_PENDING);
    }

    [Fact]
    public void Unpaid_cancelled_qr_cannot_receive_confirmation()
    {
        var order = CreateQr();
        order.Cancel("Test");
        Assert.Throws<ConflictException>(() => order.ConfirmBankTransfer(order.TotalAmount));
        order.PaymentStatus.Should().Be(PaymentStatus.UNPAID);
    }

    [Fact]
    public void Cod_keeps_collect_on_delivery_and_rejects_qr_confirmation()
    {
        var order = CreateOrder();
        Assert.Throws<ConflictException>(() => order.ConfirmBankTransfer(order.TotalAmount));
        order.Confirm(null);
        order.Ship("Test", "TRACK", null);
        Assert.Throws<ValidationException>(() => order.Deliver(0, null));
        order.Deliver(order.TotalAmount, null);
        order.PaymentStatus.Should().Be(PaymentStatus.PAID);
    }

    [Fact]
    public void Enabled_qr_needs_valid_configuration()
    {
        new BankTransferOptions().IsValid().Should().BeTrue();
        new BankTransferOptions { Enabled = true }.IsValid().Should().BeFalse();
        new BankTransferOptions { Enabled = true, BankBin = "970422", BankName = "Test Bank", AccountNumber = "0123456789", AccountName = "TEST ACCOUNT" }.IsValid().Should().BeTrue();
    }

    private static OrderEntity CreateOrder() => OrderEntity.Create("ORD-QR-TEST", 123, "Test", "0912345678", "Address", null,
        [new OrderItemDraft(1, "Phone", "SKU", 1_000_000, 1)]);
    private static OrderEntity CreateQr()
    {
        var order = CreateOrder();
        order.UseQrPayment("Test Bank", "970422", "0123456789", "TEST ACCOUNT");
        return order;
    }
}
