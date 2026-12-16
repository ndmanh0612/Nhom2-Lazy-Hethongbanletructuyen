using PhoneStore.BuildingBlocks.Exceptions;
using PhoneStore.Modules.Inventory.Domain.Entities;
using Xunit;

namespace PhoneStore.UnitTests;

public class StockOverflowTests
{
    [Theory]
    [InlineData("import")]
    [InlineData("restore")]
    [InlineData("adjust")]
    public void Rejects_overflow_without_mutating_stock(string operation)
    {
        var stock = ProductStock.Create(1, int.MaxValue);
        Assert.Throws<ValidationException>(() =>
        {
            switch (operation)
            {
                case "import": stock.Import(1); break;
                case "restore": stock.Restore(1); break;
                case "adjust": stock.Adjust(1); break;
            }
        });
        Assert.Equal(int.MaxValue, stock.StockQuantity);
    }
}
