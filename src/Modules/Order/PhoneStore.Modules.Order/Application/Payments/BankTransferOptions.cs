using System.Text.RegularExpressions;

namespace PhoneStore.Modules.Order.Application.Payments;

public sealed class BankTransferOptions
{
    public const string SectionName = "Payments:BankTransfer";
    public bool Enabled { get; set; }
    public string BankBin { get; set; } = "";
    public string BankName { get; set; } = "";
    public string AccountNumber { get; set; } = "";
    public string AccountName { get; set; } = "";

    public bool IsValid() => !Enabled ||
        (Regex.IsMatch(BankBin, @"^\d{6}$") && Regex.IsMatch(AccountNumber, @"^\d{6,19}$")
            && !string.IsNullOrWhiteSpace(BankName) && BankName.Length <= 100
            && !string.IsNullOrWhiteSpace(AccountName) && AccountName.Length <= 100);
}
