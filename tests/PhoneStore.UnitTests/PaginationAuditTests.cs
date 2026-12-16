using Xunit;
using PhoneStore.Modules.Catalog.Application.DTOs;
using PhoneStore.Modules.Catalog.Application.Validators;
using PhoneStore.Modules.Inventory.Application.DTOs;
using PhoneStore.Modules.Inventory.Application.Validators;

namespace PhoneStore.UnitTests;

public class PaginationAuditTests
{
    [Theory]
    [InlineData(1, true)]
    [InlineData(int.MaxValue, false)]
    public void Pagination_cannot_overflow_database_offset(int page, bool valid)
    {
        Assert.Equal(valid, new ProductFilterQueryValidator().Validate(
            new ProductFilterQuery(null, null, null, null, null, null, page, 20)).IsValid);
        Assert.Equal(valid, new VariantFilterQueryValidator().Validate(
            new VariantFilterQuery(null, null, null, page, 20)).IsValid);
        Assert.Equal(valid, new StockMovementFilterQueryValidator().Validate(
            new StockMovementFilterQuery(null, null, null, null, null, page, 20)).IsValid);
    }
}
