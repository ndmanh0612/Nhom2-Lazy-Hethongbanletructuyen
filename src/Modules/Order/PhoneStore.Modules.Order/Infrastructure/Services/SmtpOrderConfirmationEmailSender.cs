using System.Globalization;
using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using PhoneStore.BuildingBlocks.Infrastructure.Email;
using PhoneStore.Modules.Order.Application.Services;
using OrderEntity = PhoneStore.Modules.Order.Domain.Entities.Order;

namespace PhoneStore.Modules.Order.Infrastructure.Services;

public sealed class SmtpOrderConfirmationEmailSender(IOptions<SmtpEmailOptions> options)
    : IOrderConfirmationEmailSender
{
    private static readonly CultureInfo ViCulture = CultureInfo.GetCultureInfo("vi-VN");
    private readonly SmtpEmailOptions _options = options.Value;

    public bool IsConfigured => _options.IsConfigured;

    public async Task SendAsync(
        string email,
        string fullName,
        OrderEntity order,
        CancellationToken cancellationToken = default)
    {
        var subject = $"Xác nhận đặt hàng thành công #{order.OrderNumber} - PhoneStore";
        var body = BuildHtmlBody(fullName, order);
        await SmtpEmailClient.SendAsync(_options, email, subject, body, isBodyHtml: true, cancellationToken);
    }

    public static string BuildHtmlBody(string fullName, OrderEntity order)
    {
        static string E(string? value) => WebUtility.HtmlEncode(value ?? string.Empty);
        static string FormatMoney(long amount) => string.Format(ViCulture, "{0:N0} đ", amount);

        var itemsRows = new StringBuilder();
        foreach (var item in order.Items)
        {
            itemsRows.AppendLine(
                $"<tr>" +
                $"<td style=\"padding:8px 12px;border-bottom:1px solid #eee;\">{E(item.ProductName)}<br><small style=\"color:#666;\">SKU: {E(item.Sku)}</small></td>" +
                $"<td style=\"padding:8px 12px;border-bottom:1px solid #eee;text-align:center;\">{item.Quantity}</td>" +
                $"<td style=\"padding:8px 12px;border-bottom:1px solid #eee;text-align:right;\">{E(FormatMoney(item.UnitPrice))}</td>" +
                $"<td style=\"padding:8px 12px;border-bottom:1px solid #eee;text-align:right;font-weight:600;\">{E(FormatMoney(item.Subtotal))}</td>" +
                $"</tr>");
        }

        var paymentText = order.PaymentMethod == "QR"
            ? "Chuyển khoản ngân hàng (QR)"
            : "Thanh toán khi nhận hàng (COD)";

        var noteSection = string.IsNullOrWhiteSpace(order.Note)
            ? string.Empty
            : $"<p style=\"margin:4px 0;\"><strong>Ghi chú:</strong> {E(order.Note)}</p>";

        return $@"<!DOCTYPE html>
<html lang=""vi"">
<body style=""margin:0;padding:24px;background:#f5f6f8;font-family:Arial,Helvetica,sans-serif;color:#222;"">
  <div style=""max-width:640px;margin:0 auto;background:#fff;border-radius:10px;overflow:hidden;border:1px solid #e5e7eb;"">
    <div style=""background:#ee4d2d;color:#fff;padding:20px 24px;"">
      <h2 style=""margin:0;font-size:20px;"">PhoneStore - Xác nhận đặt hàng thành công</h2>
    </div>
    <div style=""padding:24px;"">
      <p style=""margin-top:0;"">Xin chào <strong>{E(fullName)}</strong>,</p>
      <p>Cảm ơn bạn đã đặt hàng tại PhoneStore. Đơn hàng <strong>#{E(order.OrderNumber)}</strong> của bạn đã được tiếp nhận.</p>

      <div style=""background:#f9fafb;border:1px solid #e5e7eb;border-radius:8px;padding:14px 16px;margin:16px 0;"">
        <p style=""margin:4px 0;""><strong>Mã đơn hàng:</strong> {E(order.OrderNumber)}</p>
        <p style=""margin:4px 0;""><strong>Phương thức thanh toán:</strong> {E(paymentText)}</p>
        <p style=""margin:4px 0;""><strong>Người nhận:</strong> {E(order.ReceiverName)} — {E(order.ReceiverPhone)}</p>
        <p style=""margin:4px 0;""><strong>Địa chỉ giao hàng:</strong> {E(order.ShippingAddress)}</p>
        {noteSection}
      </div>

      <table style=""width:100%;border-collapse:collapse;margin:16px 0;font-size:14px;"">
        <thead>
          <tr style=""background:#f3f4f6;"">
            <th style=""padding:10px 12px;text-align:left;"">Sản phẩm</th>
            <th style=""padding:10px 12px;text-align:center;"">SL</th>
            <th style=""padding:10px 12px;text-align:right;"">Đơn giá</th>
            <th style=""padding:10px 12px;text-align:right;"">Thành tiền</th>
          </tr>
        </thead>
        <tbody>
          {itemsRows}
        </tbody>
      </table>

      <div style=""text-align:right;font-size:14px;line-height:1.7;"">
        <div>Tạm tính: <strong>{E(FormatMoney(order.Subtotal))}</strong></div>
        <div>Phí vận chuyển: <strong>{E(FormatMoney(order.ShippingFee))}</strong></div>
        <div style=""font-size:16px;color:#ee4d2d;margin-top:4px;"">Tổng cộng: <strong>{E(FormatMoney(order.TotalAmount))}</strong></div>
      </div>

      <p style=""margin-top:24px;font-size:13px;color:#666;"">Bạn có thể theo dõi trạng thái đơn hàng trong mục Tài khoản → Đơn hàng của tôi trên PhoneStore.</p>
    </div>
  </div>
</body>
</html>";
    }
}
