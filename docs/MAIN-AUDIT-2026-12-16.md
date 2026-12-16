# Rà soát main — 16/12/2026

## Phạm vi và bằng chứng Git

Base: `f316197810dceb4f35e18d539d1b186b8d97b497`, merge nhánh tricong vào main.
Repository: https://github.com/ndmanh0612/Nhom2-Lazy-Hethongbanletructuyen.
GitHub API xác nhận default branch là main và repository không phải fork.
Trước đợt sửa, Git history theo email author và API commits theo tài khoản
`tricong142` đều trả 9 commit. Author dùng đúng cấu hình đã có của người dùng.
Worktree riêng bảo toàn checkout main_tri_cong. Không reset, rebase hoặc force push.

Commit trên main và ô contribution trên hồ sơ là hai số liệu khác nhau.
Điều kiện ghi nhận và độ trễ hiển thị cần đối chiếu
[tài liệu GitHub](https://docs.github.com/en/account-and-profile/reference/profile-contributions-reference).
Không tạo commit rỗng hoặc thay đổi thời gian author.

## Bản đồ thực thi đã kiểm tra

| Thành phần | Entry point, luồng dữ liệu và lưu trữ |
| --- | --- |
| Host | Program.cs đăng ký module/DbContext/options, migration/seed theo cấu hình; middleware lỗi, auth, quyền, CSRF và rate limit trước controller. |
| Identity | JWT và refresh cookie; validator → service → schema identity. Kiểm tra recovery challenge, OTP, thu hồi phiên, xác minh số điện thoại, khách hàng, staff và audit. |
| Catalog | Products/admin/engagement controller → CatalogService hoặc EngagementService → schema catalog; giá và flash sale cung cấp qua contract cho Cart/Order. |
| Cart | Storefront Api.cart → controller khách/tài khoản → CartOwner → CartService/repository → schema cart. |
| Order | Checkout repricing qua Catalog, transaction dùng chung connection/DbContext, giữ tồn qua Inventory và chuyển trạng thái giỏ; payment receipt và outbox trong schema ordering. |
| Inventory | Nhập/điều chỉnh và contract giữ/hoàn kho → product_stocks, stock_movements, restored_orders; kiểm tra transaction và khóa khi đồng thời. |
| Báo cáo | ReportingService tổng hợp trên PostgreSQL; UI admin gọi API báo cáo và audit. |
| Storefront | app.js điều phối hash route; api.js quản lý phiên/request; pages.js và account-management.js hiển thị; ui.js ánh xạ fieldErrors vào input. |
| Hạ tầng | .NET 10 modular monolith, EF Core/Npgsql, PostgreSQL; Docker API/nginx; GitHub Actions chạy build, frontend, unit, architecture và integration. |

Đọc cấu hình từ appsettings và biến môi trường qua configuration/options của repo.
Database thử ở PostgreSQL cổng 15432, database test sinh riêng và database browser riêng.
Không dùng database production, không gọi dịch vụ thanh toán/email/SMS thật.

## Các nhóm lỗi đã sửa

1. Inventory: chặn tràn int trước khi thay đổi tồn kho.
2. Inventory: nhập nhiều dòng rollback cả lô khi một dòng thất bại; có thể retry.
3. Inventory: serialize nhập/điều chỉnh cùng SKU, khóa cả SKU chưa có dòng tồn;
   khóa theo thứ tự tăng dần cho lô để phối hợp với checkout.
4. Cart: thay đổi số lượng không vượt per-user limit và suất flash sale; vẫn cho giảm.
5. API: chặn offset phân trang vượt int ở Catalog và nhật ký kho.
6. Báo cáo/kho: chuyển filter ngày về UTC và từ chối khoảng ngày đảo ngược.
7. Identity: lỗi mật khẩu xác minh điện thoại trả đúng field CurrentPassword.
8. Identity: reset OTP cũ áp dụng giới hạn 72 byte UTF-8; sửa địa chỉ dùng cùng quy tắc di động Việt Nam như tạo địa chỉ.
9. Catalog: serialize upsert/delete review; wishlist chỉ bỏ qua đúng lỗi trùng unique index, trả lỗi lưu trữ khác.
10. Payment: webhook gửi lại phải khớp chính xác số tiền và invoice; không ép phần thập phân thành thanh toán hợp lệ.
11. Cart/checkout: dùng cùng khóa theo user, bao gồm trường hợp chưa có active cart.
12. Guest cart: tải bằng cookie đã hợp nhất sẽ được cấp định danh mới, không mắc kẹt ở giỏ không thể thêm hàng.
13. Middleware: client hủy request không bị ghi nhận thành lỗi server 500.
14. Cache: cart/orders/admin trả no-store, kể cả response từ chối xác thực.
15. Form: recovery/phone/customer/filter dùng helper lỗi dưới input và lỗi chung ở form; giữ giá trị và aria-describedby.
16. Login nhanh: chặn gửi trùng trong khi request đang chạy, cho thử lại khi lỗi.
17. Điều hướng: bỏ response trang cũ và lỗi route cũ; request mới của cùng trang được ưu tiên.
18. Dependency: pin Microsoft.Bcl.Cryptography 10.0.16 và Docker ASP.NET runtime 10.0.16.
19. Catalog: lưu danh mục/thương hiệu được chọn khi sửa sản phẩm; thông số null/rỗng chuẩn hóa thành {} như khi tạo. Test HTTP đọc lại kiểm tra dữ liệu đã lưu.

CI chạy `node --test tests/frontend/*.test.cjs` để bao gồm regression điều hướng mới.
Các sửa đổi không đổi schema và không cần migration mới.

## Quyết định giữ theo nghiệp vụ hiện có

- Giỏ khách nằm trên server. Cookie ngẫu nhiên 256 bit được Data Protection bảo vệ,
  HttpOnly, thời hạn 30 ngày; database dùng khóa băm, không nhận cart ID tùy ý từ khách.
- Giữ giới hạn giỏ hiện có: 50 dòng và tối đa 10 sản phẩm mỗi biến thể;
  giới hạn flash sale dùng dữ liệu Catalog. Hợp nhất giữ transaction/idempotency đã có.
- Cookie của giỏ đã hợp nhất được thay mới khi GET giỏ, không mở lại dữ liệu đã chuyển.
- Thông tin nhập riêng khi checkout là snapshot trên đơn; chỉ thao tác lưu rõ ràng mới đổi sổ địa chỉ.
- Không thêm dịch vụ/mô hình AI hoặc thay kiến trúc modular monolith.

## Validation thực sự đã chạy

- `dotnet restore PhoneStore.slnx -v:q`: thành công.
- `dotnet build PhoneStore.slnx --no-restore --configuration Release -v:q`: thành công,
  0 lỗi; build cuối còn 5 cảnh báo CS0414 trong test cũ.
- Unit Release: 264 qua; Architecture Release: 7 qua.
- Integration Release toàn bộ trước sửa metadata cuối: 293 qua, 0 fail/skip.
- Regression sau sửa Catalog cuối: 67 qua, 0 fail/skip (Catalog, engagement và checkout); unit 264 và architecture 7 chạy lại cũng qua.
- Lượt regression Catalog đầu có 4 test thất bại vì sản phẩm thử không có SKU bị công khai;
  đã giữ sản phẩm ở trạng thái bản nháp và chạy lại cả 67 test thành công.
- Frontend: `node --test tests/frontend/*.test.cjs`: 17 qua.
- Storefront: `npm test --prefix tests/storefront`: 13 qua.
- Package audit API với include-transitive: không báo package dễ bị tấn công từ nguồn NuGet hiện tại;
  xác minh dependency resolved Microsoft.Bcl.Cryptography là 10.0.16.
- NuGet có bản 10.0.16 và registry MCR trả HTTP 200 cho manifest runtime 10.0.16.
- Migration toàn bộ DbContext chạy trên database mới; host khởi động lại với database đã seed thành công.
  Không thêm migration và không diễn tập nâng cấp từ bản sao database production.

Playwright trên storefront chạy thật với database riêng đã kiểm tra:

| Luồng | Kết quả |
| --- | --- |
| Recovery lỗi field từ backend mô phỏng | Lỗi dưới input, aria-invalid/aria-describedby, giữ email, sửa input xóa lỗi. |
| Recovery lỗi chung 503 mô phỏng | Hiển thị tại form; không báo gửi OTP thành công. |
| Login nhanh | Hai submit đồng thời tạo một request; nút được bật lại sau lỗi. |
| Request trang chủ chậm, chuyển sang giỏ | Giữ đúng hash giỏ và nội dung giỏ sau khi request cũ trả về. |
| Giỏ khách qua reload và đăng nhập | Giữ số lượng 1 sau reload; hợp nhất giỏ tài khoản và khách thành 2. |
| Checkout | Có thông tin điền sẵn, đổi được địa chỉ đã lưu và nhập riêng. Đơn lưu đúng thông tin riêng; sổ địa chỉ còn 2 dòng, giỏ rỗng sau đặt COD. |

## Giới hạn

- Các test chức năng chạy trên runtime có sẵn của máy, chưa chạy trên runtime 10.0.16 hoặc build/publish Docker image.
  Production cần runtime đã vá như README; pin package không cập nhật runtime của máy chủ.
- Không xác minh gửi email/SMS thật, webhook SePay từ nhà cung cấp, MinIO thật hoặc hiệu năng dưới tải production.
- Log host thử có cảnh báo license MediatR và EF MultipleCollectionInclude; chưa xác minh license triển khai hoặc đo hiệu năng query.
- Đây là bằng chứng cho phạm vi đã kiểm tra, không phải cam kết mọi tính năng hoặc mọi race condition đều đã hoàn thiện.
