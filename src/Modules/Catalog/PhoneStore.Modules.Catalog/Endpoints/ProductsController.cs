using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using PhoneStore.BuildingBlocks.Application;
using PhoneStore.BuildingBlocks.Common;
using PhoneStore.Modules.Catalog.Application.DTOs;
using PhoneStore.Modules.Catalog.Application.Services;

namespace PhoneStore.Modules.Catalog.Endpoints;

/// <summary>
/// FR-04 / FR-05: Truy vấn danh sách và chi tiết sản phẩm (mở cho mọi khách hàng).
/// FR-13 (N2LHTBLTT-18): CRUD sản phẩm, SKU, giá và thông số kỹ thuật (quản trị).
/// </summary>
[ApiController]
[Route("api/v1/products")]
public class ProductsController : ControllerBase
{
    private readonly ICatalogService _catalogService;

    public ProductsController(ICatalogService catalogService)
    {
        _catalogService = catalogService;
    }

    /// <summary>
    /// FR-04: Danh sách sản phẩm, lọc theo danh mục, thương hiệu, khoảng giá, tìm kiếm
    /// </summary>
    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> GetProducts([FromQuery] ProductFilterQuery query, CancellationToken cancellationToken)
    {
        var result = await _catalogService.GetProductsAsync(query, cancellationToken);
        return Ok(ApiResponse<PagedResult<ProductDto>>.Ok(result.Value));
    }

    /// <summary>
    /// FR-05: Xem chi tiết sản phẩm, danh sách phiên bản và ảnh
    /// </summary>
    [HttpGet("{id:long}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetProductById(long id, CancellationToken cancellationToken)
    {
        var result = await _catalogService.GetProductByIdAsync(id, cancellationToken);
        return Ok(ApiResponse<ProductDetailDto>.Ok(result.Value));
    }

    [HttpGet("/api/v1/admin/products")]
    [Authorize(Policy = AuthorizationPolicies.RequireAdmin)]
    public async Task<IActionResult> GetAdminProducts([FromQuery] ProductFilterQuery query, CancellationToken cancellationToken)
    {
        var result = await _catalogService.GetProductsAsync(query, cancellationToken, includeInactive: true);
        return Ok(ApiResponse<PagedResult<ProductDto>>.Ok(result.Value));
    }

    [HttpGet("/api/v1/admin/products/{productId:long}")]
    [Authorize(Policy = AuthorizationPolicies.RequireAdmin)]
    public async Task<IActionResult> GetAdminProduct(long productId, CancellationToken cancellationToken)
    {
        var result = await _catalogService.GetProductByIdAsync(productId, cancellationToken, includeInactive: true);
        return Ok(ApiResponse<ProductDetailDto>.Ok(result.Value));
    }

    // -----------------------------------------------------------------------
    // FR-13 (N2LHTBLTT-18): Quản trị sản phẩm / SKU / giá / thông số kỹ thuật.
    // -----------------------------------------------------------------------

    /// <summary>
    /// FR-13: Tạo sản phẩm mới kèm các phiên bản (SKU) ban đầu.
    /// </summary>
    [HttpPost("/api/v1/admin/products")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    public async Task<IActionResult> CreateProduct([FromBody] CreateProductRequest request, CancellationToken cancellationToken)
    {
        var result = await _catalogService.CreateProductAsync(request, cancellationToken);
        return StatusCode(201, ApiResponse<ProductDetailDto>.Ok(result.Value, "Tạo sản phẩm thành công."));
    }

    /// <summary>
    /// FR-13: Cập nhật thông tin sản phẩm (danh mục, thương hiệu, tên, mô tả, thông số).
    /// </summary>
    [HttpPut("/api/v1/admin/products/{productId:long}")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    public async Task<IActionResult> UpdateProduct(
        long productId,
        [FromBody] UpdateProductRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _catalogService.UpdateProductAsync(productId, request, cancellationToken);
        return Ok(ApiResponse<ProductDetailDto>.Ok(result.Value, "Cập nhật sản phẩm thành công."));
    }

    /// <summary>
    /// FR-13: Xoá sản phẩm (ản nếu đã phát sinh dữ liệu liên quan).
    /// </summary>
    [HttpDelete("/api/v1/admin/products/{productId:long}")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    public async Task<IActionResult> DeleteProduct(long productId, CancellationToken cancellationToken)
    {
        await _catalogService.DeleteProductAsync(productId, cancellationToken);
        return Ok(ApiResponse.Ok("Xoá sản phẩm thành công."));
    }

    /// <summary>
    /// FR-13: Danh sách phiên bản (SKU), có lọc theo SKU / sản phẩm / trạng thái.
    /// </summary>
    [HttpGet("/api/v1/admin/products/variants")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    public async Task<IActionResult> GetVariants([FromQuery] VariantFilterQuery query, CancellationToken cancellationToken)
    {
        var result = await _catalogService.GetVariantsAsync(query, cancellationToken);
        return Ok(ApiResponse<PagedResult<ProductVariantDto>>.Ok(result.Value));
    }

    /// <summary>
    /// FR-13: Tạo một phiên bản (SKU) mới cho sản phẩm.
    /// </summary>
    [HttpPost("/api/v1/admin/products/{productId:long}/variants")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    public async Task<IActionResult> CreateVariant(
        long productId,
        [FromBody] CreateVariantRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _catalogService.CreateVariantAsync(productId, request, cancellationToken);
        return StatusCode(201, ApiResponse<ProductVariantDto>.Ok(result.Value, "Tạo phiên bản sản phẩm thành công."));
    }

    /// <summary>
    /// FR-13: Cập nhật phiên bản (SKU) — giá, màu, dung lượng, trạng thái.
    /// </summary>
    [HttpPut("/api/v1/admin/products/variants/{variantId:long}")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    public async Task<IActionResult> UpdateVariant(
        long variantId,
        [FromBody] UpdateVariantRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _catalogService.UpdateVariantAsync(variantId, request, cancellationToken);
        return Ok(ApiResponse<ProductVariantDto>.Ok(result.Value, "Cập nhật phiên bản sản phẩm thành công."));
    }

    /// <summary>
    /// FR-13: Xoá phiên bản (SKU) — ẩn đi nếu đã phát sinh đơn hàng.
    /// </summary>
    [HttpDelete("/api/v1/admin/products/variants/{variantId:long}")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    public async Task<IActionResult> DeleteVariant(long variantId, CancellationToken cancellationToken)
    {
        await _catalogService.DeleteVariantAsync(variantId, cancellationToken);
        return Ok(ApiResponse.Ok("Xoá phiên bản sản phẩm thành công."));
    }

    /// <summary>
    /// FR-13: Thêm ảnh sản phẩm.
    /// </summary>
    [HttpPost("/api/v1/admin/products/{productId:long}/images")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    public async Task<IActionResult> AddImage(
        long productId,
        [FromBody] CreateProductImageRequest request,
        CancellationToken cancellationToken)
    {
        var result = await _catalogService.AddProductImageAsync(productId, request, cancellationToken);
        return StatusCode(201, ApiResponse<ProductImageDto>.Ok(result.Value, "Thêm ảnh sản phẩm thành công."));
    }

    /// <summary>
    /// FR-13: Xoá ảnh sản phẩm.
    /// </summary>
    [HttpDelete("/api/v1/admin/products/images/{imageId:long}")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    public async Task<IActionResult> DeleteImage(long imageId, CancellationToken cancellationToken)
    {
        await _catalogService.DeleteProductImageAsync(imageId, cancellationToken);
        return Ok(ApiResponse.Ok("Xoá ảnh sản phẩm thành công."));
    }

    // -----------------------------------------------------------------------
    // N2LHTBLTT-30: Upload ảnh sản phẩm lên MinIO (S3-compatible object storage).
    // N2LHTBLTT-31: Sinh Presigned URL để truy cập ảnh.
    // -----------------------------------------------------------------------

    /// <summary>
    /// N2LHTBLTT-30: Upload file ảnh sản phẩm lên MinIO.
    /// Chỉ chấp nhận .jpg, .jpeg, .png, .webp. Dung lượng tối đa 5MB.
    /// </summary>
    [HttpPost("/api/v1/admin/products/{productId:long}/images/upload")]
    [Authorize(Policy = AuthorizationPolicies.RequireStaff)]
    [RequestSizeLimit(6 * 1024 * 1024)] // 6MB buffer cho multipart overhead
    public async Task<IActionResult> UploadImage(
        long productId,
        IFormFile file,
        [FromForm] int sortOrder,
        CancellationToken cancellationToken)
    {
        // Validate file
        if (file is null || file.Length == 0)
        {
            throw new PhoneStore.BuildingBlocks.Exceptions.ValidationException("file", "Vui lòng chọn file ảnh để upload.");
        }

        const long maxFileSize = 5 * 1024 * 1024; // 5MB
        if (file.Length > maxFileSize)
        {
            throw new PhoneStore.BuildingBlocks.Exceptions.ValidationException("file", "Dung lượng file không được vượt quá 5MB.");
        }

        var allowedExtensions = new[] { ".jpg", ".jpeg", ".png", ".webp" };
        var fileExtension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!allowedExtensions.Contains(fileExtension))
        {
            throw new PhoneStore.BuildingBlocks.Exceptions.ValidationException("file", "Chỉ chấp nhận file ảnh định dạng .jpg, .jpeg, .png, .webp.");
        }

        // Bảo mật: kiểm tra chữ ký (magic bytes) để chắc chắn nội dung đúng là ảnh,
        // chống upload file HTML/script đội lốt .webp (stored XSS).
        if (!await IsAllowedImageContentAsync(file, cancellationToken))
        {
            throw new PhoneStore.BuildingBlocks.Exceptions.ValidationException("file", "Nội dung file không phải ảnh JPEG/PNG/WEBP hợp lệ.");
        }

        await using var stream = file.OpenReadStream();
        var result = await _catalogService.UploadProductImageAsync(
            productId,
            stream,
            file.FileName,
            file.ContentType,
            sortOrder,
            cancellationToken);

        return StatusCode(201, ApiResponse<ProductImageDto>.Ok(result.Value, "Upload ảnh sản phẩm thành công."));
    }

    /// <summary>
    /// N2LHTBLTT-31: Sinh Presigned URL để truy cập ảnh sản phẩm (có thời hạn 1 giờ).
    /// </summary>
    [HttpGet("/api/v1/products/images/{imageId:long}/presigned-url")]
    [AllowAnonymous]
    public async Task<IActionResult> GetPresignedUrl(long imageId, CancellationToken cancellationToken)
    {
        var result = await _catalogService.GetProductImagePresignedUrlAsync(imageId, cancellationToken);
        return Ok(ApiResponse<object>.Ok(new { presignedUrl = result.Value }));
    }

    /// <summary>
    /// Kiểm tra chữ ký nhận dạng ảnh JPEG/PNG/WEBP (GIF cũng chấp nhận) ở đầu file.
    /// Chỉ đọc vài byte đầu, không nạp toàn bộ file vào bộ nhớ.
    /// </summary>
    private static async Task<bool> IsAllowedImageContentAsync(IFormFile file, CancellationToken cancellationToken)
    {
        var header = new byte[12];
        await using var stream = file.OpenReadStream();
        var read = await stream.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, cancellationToken);
        if (read < 12)
        {
            return false;
        }

        // JPEG: FF D8 FF
        if (header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
        {
            return true;
        }

        // PNG: 89 50 4E 47 0D 0A 1A 0A
        if (header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
            && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
        {
            return true;
        }

        // WEBP: "RIFF"...."WEBP" ; GIF: "GIF87a"/"GIF89a"
        var ascii = System.Text.Encoding.ASCII.GetString(header);
        return (ascii.StartsWith("RIFF", StringComparison.Ordinal) && ascii.Substring(8, 4) == "WEBP")
            || ascii.StartsWith("GIF87a", StringComparison.Ordinal)
            || ascii.StartsWith("GIF89a", StringComparison.Ordinal);
    }
}
