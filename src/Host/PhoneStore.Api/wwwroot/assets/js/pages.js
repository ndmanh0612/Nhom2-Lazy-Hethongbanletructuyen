/* ==========================================================================
   PhoneStore Storefront — Page views
   Mỗi hàm render trả về HTML string; app.js điều phối việc render + bind event.
   ========================================================================== */

const Pages = (() => {
    const escapeHtml = UI.escapeHtml;
    const formatCurrency = UI.formatCurrency;
    const formatDate = UI.formatDate;

    /* ================= HOME ================= */

    async function home() {
        UI.loading('Đang tải trang chủ...');

        const [productResult, categories, brands] = await Promise.all([
            Api.catalog.products({ page: 1, pageSize: 10, sortBy: 'newest' }).catch(() => ({ items: [] })),
            Api.catalog.categories().catch(() => []),
            Api.catalog.brands().catch(() => [])
        ]);

        const products = productResult.items || [];

        const categoryTiles = categories.length
            ? categories.slice(0, 6).map((category, index) => `
                <a class="promo-tile ${index % 4 === 1 ? 'promo-tile--blue' : index % 4 === 2 ? 'promo-tile--green' : index % 4 === 3 ? 'promo-tile--amber' : ''}"
                   href="#/danh-muc/${category.id}">
                    <b>${escapeHtml(category.name)}</b>
                    <span>Xem sản phẩm ${escapeHtml(category.name).toLowerCase()}</span>
                </a>`).join('')
            : `
                <a class="promo-tile" href="#/san-pham"><b>Điện thoại</b><span>Smartphone chính hãng</span></a>
                <a class="promo-tile promo-tile--blue" href="#/san-pham"><b>Tablet</b><span>iPad và máy tính bảng</span></a>
                <a class="promo-tile promo-tile--green" href="#/san-pham"><b>Laptop</b><span>Máy tính xách tay</span></a>
                <a class="promo-tile promo-tile--amber" href="#/san-pham"><b>Phụ kiện</b><span>Sạc, ốp lưu, tai nghe</span></a>`;

        const hotProducts = products.slice(0, 4);
        const newProducts = products.length > 4 ? products.slice(4, 10) : products;

        UI.render(`
            <section class="section" style="padding-top:18px">
                <div class="container">
                    ${UI.bannerCarousel(Mock.banners)}
                </div>
            </section>

            <section class="section" style="padding-top:0">
                <div class="container">
                    <div id="home-flash-sale"></div>
                </div>
            </section>

            <section class="section" style="padding-top:0">
                <div class="container">
                    ${UI.serviceStrip()}
                </div>
            </section>

            <section class="section" style="padding-top:0">
                <div class="container">
                    <div class="section__head">
                        <h2>Danh mục sản phẩm</h2>
                        <p>Chọn nhanh theo nhóm sản phẩm bạn quan tâm</p>
                        <a href="#/san-pham">Xem tất cả →</a>
                    </div>
                    <div class="promo-grid">${categoryTiles}</div>
                </div>
            </section>

            <section class="section" style="padding-top:0">
                <div class="container">
                    <div class="section__head">
                        <h2>Thương hiệu nổi bật</h2>
                        <p>Tìm nhanh theo thương hiệu bạn yêu thích</p>
                    </div>
                    ${UI.brandStrip()}
                </div>
            </section>

            ${hotProducts.length ? `
            <section class="section" style="padding-top:0">
                <div class="container">
                    <div class="section__head">
                        <h2>Sản phẩm bán chạy</h2>
                        <p>Được quan tâm nhiều nhất tuần này</p>
                        <a href="#/san-pham">Xem tất cả →</a>
                    </div>
                    ${UI.productGrid(hotProducts)}
                </div>
            </section>` : ''}

            <section class="section" style="padding-top:0">
                <div class="container">
                    <div class="section__head">
                        <h2>Sản phẩm mới về</h2>
                        <p>Cập nhật mỗi ngày</p>
                        <a href="#/san-pham?sortBy=newest">Xem tất cả →</a>
                    </div>
                    ${UI.productGrid(newProducts)}
                </div>
            </section>

            <section class="section" style="padding-bottom:44px">
                <div class="container">
                    <div class="section__head">
                        <h2>Tiện ích dành cho bạn</h2>
                        <p>Các chức năng hỗ trợ mua sắm</p>
                    </div>
                    <div class="promo-grid">
                        <a class="promo-tile" href="#/flash-sale"><b>⚡ Flash sale</b><span>Săn deal giá sốc theo khung giờ</span></a>
                        <a class="promo-tile promo-tile--blue" href="#/yeu-thich"><b>♥ Yêu thích</b><span>Lưu các sản phẩm bạn quan tâm</span></a>
                        <a class="promo-tile promo-tile--green" href="#/so-sanh"><b>⇄ So sánh</b><span>Đối chiếu thông số &amp; giá bán</span></a>
                        <a class="promo-tile promo-tile--amber" href="#/tra-cuu-don-hang"><b>🚚 Theo dõi đơn</b><span>Tra cứu trạng thái vận chuyển</span></a>
                    </div>
                </div>
            </section>`);

        UI.bindCarousel('banner-carousel');
        loadHomeFlashSale();
    }

    /* ================= PRODUCT LIST ================= */

    async function productList(params) {
        UI.loading('Đang tải danh sách sản phẩm...');

        const query = {
            search: params.get('search') || '',
            categoryId: params.get('categoryId') || '',
            brandId: params.get('brandId') || '',
            minPrice: params.get('minPrice') || '',
            maxPrice: params.get('maxPrice') || '',
            sortBy: params.get('sortBy') || 'newest',
            page: params.get('page') || '1',
            pageSize: params.get('pageSize') || '12'
        };

        const [result, categories, brands] = await Promise.all([
            Api.catalog.products(query),
            Api.catalog.categories().catch(() => []),
            Api.catalog.brands().catch(() => [])
        ]);

        const items = result.items || [];
        const totalPages = result.totalPages || 1;
        const currentPage = result.page || 1;

        const buildListUrl = overrides => {
            const merged = Object.assign({}, query, overrides);
            const search = new URLSearchParams();
            Object.entries(merged).forEach(([key, value]) => {
                if (value !== '' && value !== null && value !== undefined) search.set(key, value);
            });
            return `#/san-pham?${search.toString()}`;
        };

        const categoryLinks = categories.map(category => `
            <li>
                <button class="${String(query.categoryId) === String(category.id) ? 'is-active' : ''}"
                        data-filter-category="${category.id}">
                    <span>${escapeHtml(category.name)}</span><em>${category.isActive ? '' : 'Ẩn'}</em>
                </button>
            </li>`).join('');

        const brandLinks = brands.map(brand => `
            <li>
                <button class="${String(query.brandId) === String(brand.id) ? 'is-active' : ''}"
                        data-filter-brand="${brand.id}">
                    <span>${escapeHtml(brand.name)}</span>
                </button>
            </li>`).join('');

        const sortTabs = [
            { key: 'newest', label: 'Mới nhất' },
            { key: 'price_asc', label: 'Giá tăng dần' },
            { key: 'price_desc', label: 'Giá giảm dần' }
        ].map(tab => `
            <button class="${query.sortBy === tab.key ? 'is-active' : ''}" data-sort="${tab.key}">${tab.label}</button>`).join('');

        const brandChips = brands.map(brand => `
            <button class="chip ${String(query.brandId) === String(brand.id) ? 'is-active' : ''}"
                    data-filter-brand="${brand.id}">${escapeHtml(brand.name)}</button>`).join('');

        const categoryChips = categories.map(category => `
            <button class="chip ${String(query.categoryId) === String(category.id) ? 'is-active' : ''}"
                    data-filter-category="${category.id}">${escapeHtml(category.name)}</button>`).join('');

        const pagination = totalPages > 1 ? `
            <div class="pagination">
                <button ${currentPage <= 1 ? 'disabled' : ''} data-page="${currentPage - 1}">‹</button>
                ${Array.from({ length: totalPages }, (_, index) => index + 1).map(page => `
                    <button class="${page === currentPage ? 'is-active' : ''}" data-page="${page}">${page}</button>`).join('')}
                <button ${currentPage >= totalPages ? 'disabled' : ''} data-page="${currentPage + 1}">›</button>
            </div>` : '';

        UI.render(`
            ${UI.breadcrumb([
                { label: 'Trang chủ', href: '#/' },
                { label: 'Sản phẩm', href: '#/san-pham' }
            ])}
            <div class="container list-layout">
                <aside>
                    <div class="panel">
                        <div class="panel__head">Bộ lọc</div>
                        <div class="filter-group">
                            <h4>Danh mục</h4>
                            <ul class="filter-list">
                                <li><button class="${!query.categoryId ? 'is-active' : ''}" data-filter-category=""><span>Tất cả</span></button></li>
                                ${categoryLinks}
                            </ul>
                        </div>
                        <div class="filter-group">
                            <h4>Thương hiệu</h4>
                            <ul class="filter-list">
                                <li><button class="${!query.brandId ? 'is-active' : ''}" data-filter-brand=""><span>Tất cả</span></button></li>
                                ${brandLinks}
                            </ul>
                        </div>
                        <div class="filter-group">
                            <h4>Khoảng giá</h4>
                            <div class="price-inputs">
                                <input type="number" id="min-price" placeholder="Từ" value="${escapeHtml(query.minPrice)}">
                                <span>—</span>
                                <input type="number" id="max-price" placeholder="Đến" value="${escapeHtml(query.maxPrice)}">
                            </div>
                            <button class="btn btn--outline btn--sm btn--block" style="margin-top:10px" data-apply-price>Lọc</button>
                        </div>
                    </div>
                </aside>

                <div>
                    ${categoryChips ? `<div class="chip-row">${categoryChips}</div>` : ''}
                    ${brandChips ? `<div class="chip-row">${brandChips}</div>` : ''}
                    <div class="list-toolbar">
                        <span class="list-toolbar__count">Tìm thấy <b>${result.totalCount || 0}</b> sản phẩm</span>
                        ${query.search ? `<span class="list-toolbar__count">từ khóa: "${escapeHtml(query.search)}"</span>` : ''}
                        <div class="sort-tabs">${sortTabs}</div>
                    </div>
                    ${UI.productGrid(items)}
                    ${pagination}
                </div>
            </div>`);

        // Bind filter events
        document.querySelectorAll('[data-filter-category]').forEach(node => node.addEventListener('click', () => {
            window.location.hash = buildListUrl({ categoryId: node.dataset.filterCategory, page: 1 });
        }));
        document.querySelectorAll('[data-filter-brand]').forEach(node => node.addEventListener('click', () => {
            window.location.hash = buildListUrl({ brandId: node.dataset.filterBrand, page: 1 });
        }));
        document.querySelectorAll('[data-sort]').forEach(node => node.addEventListener('click', () => {
            window.location.hash = buildListUrl({ sortBy: node.dataset.sort, page: 1 });
        }));
        document.querySelectorAll('[data-page]').forEach(node => node.addEventListener('click', () => {
            window.location.hash = buildListUrl({ page: node.dataset.page });
        }));
        const applyPrice = document.querySelector('[data-apply-price]');
        if (applyPrice) {
            applyPrice.addEventListener('click', () => {
                window.location.hash = buildListUrl({
                    minPrice: document.getElementById('min-price').value,
                    maxPrice: document.getElementById('max-price').value,
                    page: 1
                });
            });
        }
    }

    /* ================= PRODUCT DETAIL ================= */

    async function productDetail(params) {
        UI.loading('Đang tải chi tiết sản phẩm...');

        const productId = params.get('id');
        const product = await Api.catalog.product(productId);
        const variants = product.variants || [];
        const images = [...(product.images || [])]
            .sort((a, b) => (Number(a.sortOrder ?? 0) - Number(b.sortOrder ?? 0)) || (Number(a.id ?? 0) - Number(b.id ?? 0)));
        const priceSummary = UI.getProductPriceSummary(product);

        // ----- SKU: nhóm theo phiên bản (dung lượng/cấu hình) → màu sắc -----
        const activeVariants = variants.filter(variant => variant.isActive !== false);
        const capacityOf = variant => variant.capacity || 'Tiêu chuẩn';
        const capacities = [...new Set(activeVariants.map(capacityOf))]
            .map(label => ({ label, minPrice: Math.min(...activeVariants.filter(v => capacityOf(v) === label).map(v => v.price)) }))
            .sort((x, y) => x.minPrice - y.minPrice);
        const pickDefault = list => list.find(v => v.stockQuantity > 0) || list[0] || null;
        let selectedVariant = capacities.length
            ? pickDefault(activeVariants.filter(v => capacityOf(v) === capacities[0].label))
            : null;

        const mainImage = UI.getProductMainImage(product);
        const galleryUrls = [...new Set([
            ...images.map(image => image.imageUrl),
            ...activeVariants.map(variant => variant.imageUrl).filter(Boolean)
        ])];
        const imagesHtml = galleryUrls.map((url, index) => `
                <button class="${index === 0 ? 'is-active' : ''}" data-image="${escapeHtml(url)}">
                    <img src="${escapeHtml(url)}" alt="${escapeHtml(product.name)}" loading="lazy">
                </button>`).join('');

        const specs = UI.parseSpecifications(product.specificationsJson);

        UI.render(`
            ${UI.breadcrumb([
                { label: 'Trang chủ', href: '#/' },
                { label: 'Sản phẩm', href: '#/san-pham' },
                { label: product.categoryName || '', href: `#/danh-muc/${product.categoryId}` },
                { label: product.name, href: `#/san-pham/${product.id}` }
            ])}
            <div class="container">
                <div class="detail">
                    <div class="detail__gallery">
                        <div class="detail__main-image" id="main-image">
                            ${mainImage
                                ? `<img src="${escapeHtml(mainImage)}" alt="${escapeHtml(product.name)}" style="max-height:100%;object-fit:contain">`
                                : UI.placeholderThumb(product, true)}
                        </div>
                        <div class="detail__thumbs">${imagesHtml}</div>
                    </div>

                    <div>
                        <h1 class="detail__title" id="detail-title">${escapeHtml(product.name)}</h1>
                        <div class="detail__sub">
                            Thương hiệu: <b>${escapeHtml(product.brandName || '')}</b> ·
                            Danh mục: <b>${escapeHtml(product.categoryName || '')}</b> ·
                            SKU: <span id="sku-label">${selectedVariant ? escapeHtml(selectedVariant.sku) : '—'}</span>
                        </div>

                        <div class="sku-price" id="sku-price"></div>

                        ${capacities.length > 1 || (capacities[0] && capacities[0].label !== 'Tiêu chuẩn') ? `
                        <div class="detail__row">
                            <h4>Phiên bản</h4>
                            <div class="sku-caps" id="sku-caps">
                                ${capacities.map(cap => `
                                    <button type="button" class="sku-cap" data-cap="${escapeHtml(cap.label)}">
                                        <strong>${escapeHtml(cap.label)}</strong>
                                        <span>${formatCurrency(cap.minPrice)}</span>
                                    </button>`).join('')}
                            </div>
                        </div>` : ''}

                        <div class="detail__row">
                            <h4>Màu sắc</h4>
                            <div class="sku-colors" id="sku-colors"></div>
                        </div>

                        <div class="detail__actions">
                            <div class="detail__cta">
                                <button class="btn btn--primary" id="btn-add-cart" ${selectedVariant ? '' : 'disabled'}>Thêm vào giỏ hàng</button>
                                <button class="btn btn--outline" id="btn-buy-now" ${selectedVariant ? '' : 'disabled'}>Mua ngay</button>
                            </div>
                            <div class="detail__aux">
                                <button class="btn btn--ghost" id="btn-wishlist">♡ Yêu thích</button>
                                <button class="btn btn--ghost" id="btn-compare" type="button" data-compare-id="${product.id}">⇄ So sánh</button>
                            </div>
                        </div>

                        <div class="detail__row" style="margin-top:20px">
                            <h4>Bảo hành &amp; vận chuyển</h4>
                            <p style="margin:0;font-size:13.5px;color:var(--ink-soft)">
                                ✔ Bảo hành chính hãng 12 tháng · ✔ Giao hàng miễn phí từ 500.000đ · ✔ Đổi trả trong 30 ngày · ✔ Thanh toán COD
                            </p>
                        </div>
                    </div>
                </div>

                <div class="info-page">
                    <h2>Mô tả sản phẩm</h2>
                    <p>${escapeHtml(product.description || 'Chưa có mô tả cho sản phẩm này.')}</p>

                    ${specs.length ? `
                        <h3>Thông số kỹ thuật</h3>
                        <table class="spec-table">
                            <tbody>
                                ${specs.map(spec => `<tr><td>${escapeHtml(spec.key)}</td><td>${escapeHtml(spec.value)}</td></tr>`).join('')}
                            </tbody>
                        </table>` : ''}

                    <h3>Đánh giá sản phẩm</h3>
                    <div id="reviews-box"><p class="field__hint">Đang tải đánh giá…</p></div>
                </div>
            </div>`);

        // ----- Chọn phiên bản / màu sắc -----
        const showImage = url => {
            if (!url) return;
            document.getElementById('main-image').innerHTML =
                `<img src="${escapeHtml(url)}" alt="${escapeHtml(product.name)}" style="max-height:100%;object-fit:contain">`;
            document.querySelectorAll('[data-image]').forEach(item => item.classList.toggle('is-active', item.dataset.image === url));
        };

        const renderSku = changeImage => {
            if (!selectedVariant) {
                document.getElementById('sku-colors').innerHTML = '<p style="color:var(--ink-soft)">Sản phẩm chưa có phiên bản để bán.</p>';
                return;
            }
            const cap = capacityOf(selectedVariant);
            document.querySelectorAll('[data-cap]').forEach(btn => btn.classList.toggle('is-active', btn.dataset.cap === cap));

            const colorVariants = activeVariants.filter(v => capacityOf(v) === cap);
            document.getElementById('sku-colors').innerHTML = colorVariants.map(v => `
                <button type="button" class="sku-color${v.id === selectedVariant.id ? ' is-active' : ''}${v.stockQuantity > 0 ? '' : ' is-out'}" data-variant="${v.id}">
                    <img src="${escapeHtml(v.imageUrl || mainImage)}" alt="${escapeHtml(v.color)}" loading="lazy">
                    <span>
                        <strong>${escapeHtml(v.color || 'Mặc định')}</strong>
                        <small>${v.stockQuantity > 0 ? formatCurrency(v.flashPrice && v.flashPrice < v.price ? v.flashPrice : v.price) : 'Tạm hết hàng'}</small>
                    </span>
                </button>`).join('');
            document.querySelectorAll('#sku-colors [data-variant]').forEach(node => node.addEventListener('click', () => {
                selectedVariant = activeVariants.find(v => v.id === Number(node.dataset.variant));
                renderSku(true);
            }));

            const v = selectedVariant;
            const isFlash = Boolean(v.flashPrice) && v.flashPrice < v.price;
            const nowPrice = isFlash ? v.flashPrice : v.price;
            const oldPrice = isFlash ? v.price : v.originalPrice;
            const discount = oldPrice && oldPrice > nowPrice ? Math.round((1 - nowPrice / oldPrice) * 100) : 0;
            document.getElementById('sku-price').innerHTML = `
                ${isFlash ? `<div class="sku-flash">⚡ <b>Flash Sale</b> · Kết thúc sau ${UI.countdownMarkup()} · Còn ${v.flashRemaining} suất · Tối đa ${v.flashPerUserLimit}/người</div>` : ''}
                <div class="sku-price__main">
                    <div class="sku-price__now">${formatCurrency(nowPrice)}</div>
                    ${discount ? `<div class="sku-price__old"><del>${formatCurrency(oldPrice)}</del><span class="sku-price__badge">-${discount}%</span></div>` : ''}
                </div>
                <div class="sku-price__or">Hoặc</div>
                <div class="sku-price__inst">
                    <div><b>${formatCurrency(Math.round(nowPrice / 12 / 100) * 100)}</b> /tháng</div>
                    <small>12 tháng, lãi suất 0%</small>
                </div>
                <div class="sku-price__stock${v.stockQuantity > 0 ? '' : ' is-out'}">
                    ${v.stockQuantity > 0 ? `✔ Còn hàng (${v.stockQuantity} sản phẩm)` : '✖ Tạm hết hàng'}
                </div>`;

            if (isFlash) {
                // Hết giờ flash sale thì dựng lại trang để về giá thường.
                UI.bindCountdown(document.getElementById('sku-price'), Date.parse(v.flashEndsAt), () => productDetail(params));
            }

            const suffix = cap !== 'Tiêu chuẩn' && !product.name.includes(cap) ? ` ${cap}` : '';
            const colorSuffix = v.color && v.color !== 'Mặc định' ? ` - ${v.color}` : '';
            document.getElementById('detail-title').textContent = `${product.name}${suffix}${colorSuffix}`;
            document.getElementById('sku-label').textContent = v.sku;
            const outOfStock = v.stockQuantity <= 0;
            document.getElementById('btn-add-cart').disabled = outOfStock;
            document.getElementById('btn-buy-now').disabled = outOfStock;
            if (changeImage) showImage(v.imageUrl);
        };

        document.querySelectorAll('[data-cap]').forEach(btn => btn.addEventListener('click', () => {
            const list = activeVariants.filter(v => capacityOf(v) === btn.dataset.cap);
            selectedVariant = list.find(v => v.color === (selectedVariant && selectedVariant.color) && v.stockQuantity > 0)
                || pickDefault(list);
            renderSku(true);
        }));
        renderSku(true);

        // Image gallery
        document.querySelectorAll('[data-image]').forEach(node => node.addEventListener('click', () => {
            document.querySelectorAll('[data-image]').forEach(item => item.classList.remove('is-active'));
            node.classList.add('is-active');
            document.getElementById('main-image').innerHTML =
                `<img src="${escapeHtml(node.dataset.image)}" alt="${escapeHtml(product.name)}" style="max-height:100%;object-fit:contain">`;
        }));

        document.getElementById('btn-add-cart').addEventListener('click', () => addToCart(selectedVariant, product, 1));
        document.getElementById('btn-buy-now').addEventListener('click', async () => {
            const added = await addToCart(selectedVariant, product, 1, true);
            if (added) {
                window.location.hash = '#/thanh-toan';
            }
        });
        loadReviews(product.id);
        document.getElementById('btn-wishlist').addEventListener('click', () => {
            const list = Mock.toggleWishlist(product.id);
            App.pushWishlist(product.id, list.includes(product.id));
            UI.toast(list.includes(product.id) ? 'Đã thêm vào danh sách yêu thích.' : 'Đã bỏ khỏi danh sách yêu thích.', 'success');
        });
        document.getElementById('btn-compare').addEventListener('click', () => {
            App.compareProducts(product);
        });
    }

    /** Tải và hiển thị đánh giá thật từ API, kèm form gửi đánh giá cho người đã đăng nhập. */
    async function loadReviews(productId) {
        const box = document.getElementById('reviews-box');
        if (!box) return;
        let data;
        try {
            data = await Api.engagement.getReviews(productId);
        } catch (error) {
            box.innerHTML = `<p class="field__hint">${escapeHtml(error.message || 'Không tải được đánh giá.')}</p>`;
            return;
        }

        const me = Api.getUser();
        const mine = me ? data.items.find(r => r.userId === me.id) : null;
        const list = data.items.map(review => `
            <div class="order-item-row" style="align-items:flex-start;padding:12px 0;border-bottom:1px solid var(--line)">
                <div style="flex:1">
                    <b>${escapeHtml(review.reviewerName)}</b>
                    <span style="margin-left:8px;color:var(--amber);font-size:12px">${'★'.repeat(review.rating)}${'☆'.repeat(5 - review.rating)}</span>
                    <span style="display:block;color:var(--ink-soft);font-size:12px">${new Date(review.createdAt).toLocaleDateString('vi-VN')}</span>
                    ${review.comment ? `<p style="margin:6px 0 0;font-size:13.5px">${escapeHtml(review.comment)}</p>` : ''}
                </div>
            </div>`).join('');

        const form = Api.isAuthenticated() ? `
            <form id="review-form" class="form" style="margin-top:14px">
                <label class="field"><span class="field__label">Số sao</span>
                    <select name="rating">${[5, 4, 3, 2, 1].map(n => `<option value="${n}" ${mine && mine.rating === n ? 'selected' : ''}>${n} sao</option>`).join('')}</select>
                </label>
                <label class="field"><span class="field__label">Nhận xét</span>
                    <textarea name="comment" rows="3" maxlength="1000" placeholder="Chia sẻ trải nghiệm của bạn">${mine ? escapeHtml(mine.comment) : ''}</textarea>
                </label>
                <div class="form__error" id="review-error" hidden></div>
                <button class="btn btn--primary" type="submit">${mine ? 'Cập nhật đánh giá' : 'Gửi đánh giá'}</button>
                ${mine ? '<button class="btn btn--ghost" type="button" id="review-delete">Xoá đánh giá</button>' : ''}
            </form>`
            : '<p class="field__hint" style="margin-top:12px"><a href="#/dang-nhap">Đăng nhập</a> để gửi đánh giá.</p>';

        box.innerHTML = `
            <p><b>${data.count ? data.averageRating.toFixed(1) + ' / 5' : 'Chưa có đánh giá'}</b>
               ${data.count ? `<span class="field__hint"> · ${data.count} đánh giá</span>` : ''}</p>
            ${list}${form}`;

        const reviewForm = document.getElementById('review-form');
        if (!reviewForm) return;
        const errorBox = document.getElementById('review-error');
        reviewForm.addEventListener('submit', async event => {
            event.preventDefault();
            errorBox.hidden = true;
            try {
                await Api.engagement.saveReview(productId, Number(reviewForm.rating.value), reviewForm.comment.value);
                UI.toast('Đã lưu đánh giá.', 'success');
                loadReviews(productId);
            } catch (error) {
                errorBox.hidden = false;
                errorBox.textContent = formatAuthError(error);
            }
        });
        const del = document.getElementById('review-delete');
        if (del) {
            del.addEventListener('click', async () => {
                try {
                    await Api.engagement.deleteReview(productId);
                    UI.toast('Đã xoá đánh giá.', 'success');
                    loadReviews(productId);
                } catch (error) {
                    UI.toast(error.message, 'error');
                }
            });
        }
    }

    function parseSpecifications(json) {
        return UI.parseSpecifications(json);
    }

    async function addToCart(variant, product, quantity = 1, silent = false) {
        if (!variant) {
            UI.toast('Vui lòng chọn phiên bản sản phẩm.', 'error');
            return false;
        }
        if (!Api.isAuthenticated()) {
            UI.toast('Vui lòng đăng nhập để thêm vào giỏ hàng.', 'error');
            App.openQuickLogin();
            return false;
        }
        try {
            await Api.cart.addItem(variant.id, quantity);
            await App.refreshCartBadge();
            if (!silent) {
                UI.toast(`Đã thêm ${variant.color} ${variant.capacity} vào giỏ hàng.`, 'success');
            }
            return true;
        } catch (error) {
            UI.toast(error.message, 'error');
            return false;
        }
    }

    /* ================= CART ================= */

    async function cart() {
        if (!Api.isAuthenticated()) {
            UI.render(`
                <div class="container">
                    ${UI.emptyState('🛒', 'Bạn chưa đăng nhập', 'Đăng nhập để xem giỏ hàng của bạn.',
                        '<button class="btn btn--primary" id="btn-login-redirect">Đăng nhập</button>')}
                </div>`);
            document.getElementById('btn-login-redirect').addEventListener('click', () => App.openQuickLogin());
            return;
        }

        UI.loading('Đang tải giỏ hàng...');
        const cartData = await Api.cart.get();

        if (!cartData.items || cartData.items.length === 0) {
            UI.render(`
                ${UI.breadcrumb([{ label: 'Trang chủ', href: '#/' }, { label: 'Giỏ hàng', href: '#/gio-hang' }])}
                <div class="container">
                    ${UI.emptyState('🛒', 'Giỏ hàng đang trống', 'Hãy thêm sản phẩm bạn quan tâm vào giỏ hàng.',
                        '<a class="btn btn--primary" href="#/san-pham">Tiếp tục mua sắm</a>')}
                </div>`);
            return;
        }

        const rows = cartData.items.map(item => `
            <tr data-cart-item="${item.id}">
                <td style="width:64px">
                    <div class="order-item-row__thumb">${escapeHtml((item.productName || '?').charAt(0).toUpperCase())}</div>
                </td>
                <td>
                    <b>${escapeHtml(item.productName)}</b><br>
                    <small style="color:var(--ink-soft)">SKU: ${escapeHtml(item.sku)}</small>
                </td>
                <td>${formatCurrency(item.unitPrice)}</td>
                <td>
                    <span class="qty">
                        <button data-qty-decrease="${item.id}">−</button>
                        <span>${item.quantity}</span>
                        <button data-qty-increase="${item.id}">+</button>
                    </span>
                </td>
                <td><b>${formatCurrency(item.subtotal)}</b></td>
                <td><button class="btn btn--ghost btn--sm" data-remove-item="${item.id}">Xóa</button></td>
            </tr>`).join('');

        const shippingFee = cartData.subtotal >= 10000000 ? 0 : 30000;
        const total = cartData.subtotal + shippingFee;

        UI.render(`
            ${UI.breadcrumb([{ label: 'Trang chủ', href: '#/' }, { label: 'Giỏ hàng', href: '#/gio-hang' }])}
            <div class="container cart-layout">
                <div class="panel">
                    <div class="panel__head">Giỏ hàng của bạn <span class="badge badge--muted">${cartData.totalQuantity} sản phẩm</span></div>
                    <div style="overflow-x:auto">
                        <table class="cart-table">
                            <thead><tr><th></th><th>Sản phẩm</th><th>Đơn giá</th><th>Số lượng</th><th>Tổng</th><th></th></tr></thead>
                            <tbody>${rows}</tbody>
                        </table>
                    </div>
                    <div style="padding:14px 16px;display:flex;gap:10px;flex-wrap:wrap">
                        <a class="btn btn--ghost" href="#/san-pham">← Tiếp tục mua sắm</a>
                    </div>
                </div>

                <aside class="panel">
                    <div class="panel__head">Tóm tắt đơn hàng</div>
                    <div class="panel__body">
                        <div class="summary-row"><span>Tổng tiền hàng (${cartData.totalQuantity} sản phẩm)</span><b>${formatCurrency(cartData.subtotal)}</b></div>
                        <div class="summary-row"><span>Phí vận chuyển</span><b>${shippingFee === 0 ? 'Miễn phí' : formatCurrency(shippingFee)}</b></div>
                        ${shippingFee > 0 ? '<p style="font-size:12px;color:var(--ink-soft);margin:4px 0 0">Mua thêm ' + formatCurrency(10000000 - cartData.subtotal) + ' để được miễn phí vận chuyển.</p>' : ''}
                        <div class="summary-row summary-row--total"><span>Tổng cộng</span><b>${formatCurrency(total)}</b></div>
                        <a class="btn btn--primary btn--block" href="#/thanh-toan" style="margin-top:14px">Tiến hành thanh toán</a>
                        <p style="font-size:12px;color:var(--ink-soft);text-align:center;margin:10px 0 0">Chọn COD hoặc chuyển khoản QR tại bước thanh toán.</p>
                    </div>
                </aside>
            </div>`);

        document.querySelectorAll('[data-qty-increase]').forEach(node => node.addEventListener('click', () => changeQuantity(node.dataset.qtyIncrease, 1)));
        document.querySelectorAll('[data-qty-decrease]').forEach(node => node.addEventListener('click', () => changeQuantity(node.dataset.qtyDecrease, -1)));
        document.querySelectorAll('[data-remove-item]').forEach(node => node.addEventListener('click', async () => {
            try {
                await Api.cart.removeItem(node.dataset.removeItem);
                UI.toast('Đã xóa sản phẩm khỏi giỏ hàng.', 'success');
                await App.refreshCartBadge();
                cart();
            } catch (error) {
                UI.toast(error.message, 'error');
            }
        }));
    }

    async function changeQuantity(cartItemId, delta) {
        const row = document.querySelector(`[data-cart-item="${cartItemId}"]`);
        const quantityCell = row ? row.querySelector('.qty span') : null;
        const nextQuantity = Number(quantityCell.textContent) + delta;
        if (nextQuantity < 1) return;
        if (nextQuantity > 10) {
            UI.toast('Mỗi sản phẩm tối đa 10 đơn vị.', 'error');
            return;
        }
        try {
            await Api.cart.updateItem(cartItemId, nextQuantity);
            await App.refreshCartBadge();
            cart();
        } catch (error) {
            UI.toast(error.message, 'error');
        }
    }

    /* ================= CHECKOUT ================= */

    async function checkout() {
        if (!Api.isAuthenticated()) {
            window.location.hash = '#/dang-nhap';
            return;
        }

        UI.loading('Đang chuẩn bị thanh toán...');

        const checkoutRoute = window.location.hash;
        const [cartData, addressResult, profile, paymentOptions] = await Promise.all([
            Api.cart.get(),
            Api.auth.addresses().catch(() => null),
            Api.auth.profile().catch(() => null),
            Api.order.paymentOptions()
        ]);
        if (window.location.hash !== checkoutRoute) return;

        if (!cartData.items || cartData.items.length === 0) {
            window.location.hash = '#/gio-hang';
            return;
        }

        const addresses = addressResult || [];
        const defaultIndex = addresses.findIndex(address => address.isDefault);
        const initialIndex = addresses.length ? Math.max(0, defaultIndex) : -1;
        let manualAddress = {
            receiverName: profile?.fullName || Api.getUser()?.fullName || '',
            receiverPhone: profile?.phone || '',
            addressText: ''
        };
        const selected = addresses[initialIndex] || manualAddress;
        const shippingFee = cartData.subtotal >= 10000000 ? 0 : 30000;

        UI.render(`
            ${UI.breadcrumb([
                { label: 'Trang chủ', href: '#/' },
                { label: 'Giỏ hàng', href: '#/gio-hang' },
                { label: 'Thanh toán', href: '#/thanh-toan' }
            ])}
            <div class="container cart-layout">
                <div>
                    <div class="panel" style="margin-bottom:16px">
                        <div class="panel__head">Thông tin người nhận</div>
                        <div class="panel__body">
                            <form class="form" id="checkout-form">
                                ${addressResult === null ? '<p role="status">Không tải được địa chỉ đã lưu. Bạn vẫn có thể nhập thông tin nhận hàng.</p>' : ''}
                                ${addresses.length ? `
                                    <label class="field">
                                        <span class="field__label">Chọn địa chỉ nhận hàng</span>
                                        <select name="addressChoice">
                                            ${addresses.map((address, index) =>
                                                `<option value="${index}"${index === initialIndex ? ' selected' : ''}>${escapeHtml(address.receiverName)} · ${escapeHtml(address.addressText)}${address.isDefault ? ' (mặc định)' : ''}</option>`
                                            ).join('')}
                                            <option value="manual">Nhập địa chỉ khác cho đơn này</option>
                                        </select>
                                    </label>` : ''}
                                <div class="form__grid-2">
                                    <label class="field">
                                        <span class="field__label">Họ và tên người nhận *</span>
                                        <input name="receiverName" required value="${escapeHtml(selected.receiverName)}" placeholder="Nguyễn Văn A">
                                    </label>
                                    <label class="field">
                                        <span class="field__label">Số điện thoại *</span>
                                        <input name="receiverPhone" required value="${escapeHtml(selected.receiverPhone)}" placeholder="0912345678">
                                    </label>
                                </div>
                                <label class="field">
                                    <span class="field__label">Địa chỉ nhận hàng *</span>
                                    <textarea name="shippingAddress" rows="3" required placeholder="Số nhà, đường, phường/xã, quận/huyện, tỉnh/thành">${escapeHtml(selected.addressText)}</textarea>
                                </label>
                                <label class="field">
                                    <span class="field__label">Ghi chú cho đơn hàng</span>
                                    <textarea name="note" rows="2" placeholder="Ví dụ: gọi trước khi giao"></textarea>
                                </label>
                                <fieldset class="payment-methods">
                                    <legend>Phương thức thanh toán</legend>
                                    <label><input type="radio" name="paymentMethod" value="COD" checked> Thanh toán khi nhận hàng (COD)</label>
                                    ${paymentOptions.qrEnabled ? '<label><input type="radio" name="paymentMethod" value="QR"> Chuyển khoản ngân hàng bằng QR</label>' : ''}
                                    <p>Thanh toán QR được nhân viên xác nhận sau khi đối soát tiền vào tài khoản.</p>
                                </fieldset>
                                <div class="form__error" id="checkout-error" hidden></div>
                                <button class="btn btn--primary btn--block" type="submit" style="padding:13px">Đặt hàng</button>
                            </form>
                        </div>
                    </div>
                </div>

                <aside class="panel">
                    <div class="panel__head">Đơn hàng</div>
                    <div class="panel__body">
                        ${cartData.items.map(item => `
                            <div class="order-item-row" style="margin-bottom:10px">
                                <div class="order-item-row__thumb">${escapeHtml((item.productName || '?').charAt(0).toUpperCase())}</div>
                                <div class="order-item-row__info">
                                    <b>${escapeHtml(item.productName)}</b>
                                    <span>${escapeHtml(item.sku)} · x${item.quantity}</span>
                                </div>
                                <b>${formatCurrency(item.subtotal)}</b>
                            </div>`).join('')}
                        <div class="summary-row"><span>Tổng tiền hàng</span><b>${formatCurrency(cartData.subtotal)}</b></div>
                        <div class="summary-row"><span>Phí vận chuyển</span><b>${shippingFee === 0 ? 'Miễn phí' : formatCurrency(shippingFee)}</b></div>
                        <div class="summary-row summary-row--total"><span>Tổng cộng</span><b>${formatCurrency(cartData.subtotal + shippingFee)}</b></div>
                    </div>
                </aside>
            </div>`);

        const checkoutForm = document.getElementById('checkout-form');
        const choice = checkoutForm.elements.namedItem('addressChoice');
        if (choice) {
            const { receiverName, receiverPhone, shippingAddress } = checkoutForm.elements;
            choice.addEventListener('change', () => {
                const address = choice.value === 'manual' ? manualAddress : addresses[Number(choice.value)];
                receiverName.value = address.receiverName;
                receiverPhone.value = address.receiverPhone;
                shippingAddress.value = address.addressText;
            });

            for (const field of [receiverName, receiverPhone, shippingAddress]) {
                field.addEventListener('input', () => {
                    choice.value = 'manual';
                    manualAddress = {
                        receiverName: receiverName.value,
                        receiverPhone: receiverPhone.value,
                        addressText: shippingAddress.value
                    };
                });
            }
        }

        document.getElementById('checkout-form').addEventListener('submit', async event => {
            event.preventDefault();
            const errorBox = document.getElementById('checkout-error');
            const form = event.target;
            const submitButton = form.querySelector('button[type="submit"]');
            submitButton.disabled = true;

            try {
                const created = await Api.order.checkout({
                    receiverName: form.receiverName.value.trim(),
                    receiverPhone: form.receiverPhone.value.trim(),
                    shippingAddress: form.shippingAddress.value.trim(),
                    note: form.note.value.trim() || null,
                    paymentMethod: form.paymentMethod.value
                });
                await App.refreshCartBadge();
                UI.toast('Đặt hàng thành công!', 'success');
                window.location.hash = `#/don-hang/${created.id}`;
            } catch (error) {
                errorBox.hidden = false;
                errorBox.textContent = error.message;
                submitButton.disabled = false;
            }
        });
    }

    /* ================= ORDERS ================= */

    async function orders() {
        if (!Api.isAuthenticated()) {
            window.location.hash = '#/dang-nhap';
            return;
        }

        UI.loading('Đang tải đơn hàng...');
        const result = await Api.order.list({ page: 1, pageSize: 20 });
        const items = result.items || [];

        if (items.length === 0) {
            UI.render(`
                ${UI.breadcrumb([{ label: 'Trang chủ', href: '#/' }, { label: 'Đơn hàng', href: '#/don-hang' }])}
                <div class="container">
                    ${UI.emptyState('📦', 'Bạn chưa có đơn hàng nào', 'Các đơn hàng đã đặt sẽ hiển thị tại đây.',
                        '<a class="btn btn--primary" href="#/san-pham">Tiếp tục mua sắm</a>')}
                </div>`);
            return;
        }

        UI.render(`
            ${UI.breadcrumb([{ label: 'Trang chủ', href: '#/' }, { label: 'Đơn hàng', href: '#/don-hang' }])}
            <div class="container" style="padding-bottom:40px">
                <div class="section__head"><h2>Đơn hàng của tôi</h2><p>${result.totalCount} đơn hàng</p></div>
                ${items.map(orderCard).join('')}
            </div>`);

        bindOrderActions();
    }

    function orderCard(order) {
        const canCancel = !Api.isStaff() && (order.status === 'PENDING' || order.status === 'CONFIRMED');
        return `
            <div class="order-card">
                <div class="order-card__head">
                    <span class="order-card__no">Đơn #${escapeHtml(order.orderNumber)}</span>
                    ${UI.statusChip(order.status)}
                    <span class="order-card__date">${formatDate(order.createdAt)}</span>
                    <span class="order-card__total">${formatCurrency(order.totalAmount)}</span>
                </div>
                <div class="order-card__items">
                    ${(order.items || []).map(item => `
                        <div class="order-item-row">
                            <div class="order-item-row__thumb">${escapeHtml((item.productName || '?').charAt(0).toUpperCase())}</div>
                            <div class="order-item-row__info">
                                <b>${escapeHtml(item.productName)}</b>
                                <span>${escapeHtml(item.sku)} · x${item.quantity} · ${formatCurrency(item.unitPrice)}</span>
                            </div>
                        </div>`).join('')}
                </div>
                <div class="order-card__foot">
                    <span style="margin-right:auto;font-size:12.5px;color:var(--ink-soft)">
                        ${escapeHtml(order.shippingAddress || '')}
                    </span>
                    ${canCancel ? `<button class="btn btn--ghost btn--sm" data-cancel-order="${order.id}">Hủy đơn</button>` : ''}
                    <a class="btn btn--outline btn--sm" href="#/don-hang/${order.id}">Chi tiết</a>
                </div>
            </div>`;
    }

    function bindOrderActions() {
        document.querySelectorAll('[data-cancel-order]').forEach(node => node.addEventListener('click', async () => {
            const reason = await UI.prompt('Hủy đơn hàng', 'Lý do hủy đơn (bắt buộc):', 'Không còn nhu cầu');
            if (!reason) return;
            try {
                await Api.order.cancel(node.dataset.cancelOrder, reason);
                UI.toast('Đã hủy đơn. Tồn kho sẽ được hoàn sau khi xử lý; khoản QR đã trả sẽ chờ hoàn tiền.', 'success');
                orders();
            } catch (error) {
                UI.toast(error.message, 'error');
            }
        }));
    }

    async function orderDetail(params) {
        if (!Api.isAuthenticated()) {
            window.location.hash = '#/dang-nhap';
            return;
        }

        UI.loading('Đang tải chi tiết đơn hàng...');
        const order = await Api.order.detail(params.get('id'));
        const payment = order.paymentMethod === 'QR' ? await Api.order.payment(order.id) : null;

        const timeline = (order.statusHistories || []).map(history => `
            <div class="order-item-row" style="align-items:flex-start;padding:10px 0;border-bottom:1px solid var(--line)">
                <div style="flex:1">
                    <b>${escapeHtml(history.fromStatus || 'Tạo đơn')} → ${escapeHtml(history.toStatus)}</b>
                    ${history.note ? `<span style="display:block;color:var(--ink-soft);font-size:12.5px">${escapeHtml(history.note)}</span>` : ''}
                </div>
                <span style="font-size:12.5px;color:var(--ink-soft)">${formatDate(history.changedAt)}</span>
            </div>`).join('');

        const canCancel = !Api.isStaff() && (order.status === 'PENDING' || order.status === 'CONFIRMED');

        UI.render(`
            ${UI.breadcrumb([
                { label: 'Trang chủ', href: '#/' },
                { label: 'Đơn hàng', href: '#/don-hang' },
                { label: order.orderNumber, href: `#/don-hang/${order.id}` }
            ])}
            <div class="container" style="padding-bottom:40px">
                <div class="order-card">
                    <div class="order-card__head">
                        <span class="order-card__no">Đơn #${escapeHtml(order.orderNumber)}</span>
                        ${UI.statusChip(order.status)}
                        <span class="order-card__date">Đặt lúc ${formatDate(order.createdAt)}</span>
                        <span class="order-card__total">${formatCurrency(order.totalAmount)}</span>
                    </div>

                    <div class="info-grid" style="margin:16px 0">
                        <div class="info-tile"><b>Người nhận</b><span>${escapeHtml(order.receiverName)}<br>${escapeHtml(order.receiverPhone)}</span></div>
                        <div class="info-tile"><b>Địa chỉ</b><span>${escapeHtml(order.shippingAddress)}</span></div>
                        <div class="info-tile"><b>Thanh toán</b><span>${order.paymentMethod === 'QR' ? 'Chuyển khoản QR' : 'COD'} · ${escapeHtml(paymentLabel(order.paymentStatus))}</span></div>
                    </div>

                    ${payment ? paymentPanel(payment) : ''}
                    ${order.note ? `<p style="font-size:13.5px;color:var(--ink-soft)"><b>Ghi chú:</b> ${escapeHtml(order.note)}</p>` : ''}

                    <h3 style="font-size:16px;margin:18px 0 8px">Sản phẩm</h3>
                    ${(order.items || []).map(item => `
                        <div class="order-item-row" style="padding:9px 0">
                            <div class="order-item-row__thumb">${escapeHtml((item.productName || '?').charAt(0).toUpperCase())}</div>
                            <div class="order-item-row__info">
                                <b>${escapeHtml(item.productName)}</b>
                                <span>${escapeHtml(item.sku)} · x${item.quantity} · ${formatCurrency(item.unitPrice)}</span>
                            </div>
                            <b>${formatCurrency(item.subtotal)}</b>
                        </div>`).join('')}

                    <div style="margin-top:14px;border-top:1px solid var(--line);padding-top:12px;max-width:320px;margin-left:auto">
                        <div class="summary-row"><span>Tổng tiền hàng</span><b>${formatCurrency(order.subtotal)}</b></div>
                        <div class="summary-row"><span>Phí vận chuyển</span><b>${formatCurrency(order.shippingFee)}</b></div>
                        <div class="summary-row summary-row--total"><span>Tổng cộng</span><b>${formatCurrency(order.totalAmount)}</b></div>
                    </div>

                    <div class="order-card__foot" style="margin-top:16px">
                        ${canCancel ? '<button class="btn btn--ghost btn--sm" data-cancel-order="' + order.id + '">Hủy đơn</button>' : ''}
                        <a class="btn btn--outline btn--sm" href="${Api.isStaff() ? '#/tai-khoan' : '#/don-hang'}">← ${Api.isStaff() ? 'Về trang nhân viên' : 'Về danh sách đơn'}</a>
                    </div>
                </div>

                <div class="order-card">
                    <h3 style="font-size:16px;margin:0 0 8px">Lịch sử trạng thái</h3>
                    ${timeline || '<p style="font-size:13.5px;color:var(--ink-soft)">Chưa có lịch sử.</p>'}
                </div>

                <div class="order-card">
                    <h3 style="font-size:16px;margin:0 0 8px">Theo dõi vận chuyển</h3>
                    <p style="font-size:13.5px;color:var(--ink-soft);margin:0">
                        Đơn vị vận chuyển: <b>${escapeHtml(order.carrier || 'Chưa cập nhật')}</b> ·
                        Mã vận đơn: <b>${escapeHtml(order.trackingNumber || 'Chưa cập nhật')}</b>
                    </p>
                </div>
            </div>`);

        bindOrderActions();
        bindPaymentActions(order.id, payment);
    }

    function paymentLabel(status) {
        return ({ UNPAID: 'Chưa thanh toán', PAID: 'Đã thanh toán', REFUND_PENDING: 'Chờ hoàn tiền', REFUNDED: 'Đã hoàn tiền' })[status] || 'Chưa thanh toán';
    }

    function paymentPanel(payment) {
        const isStaff = Api.isStaff();
        const gatewayPayment = payment.confirmationMode === 'SEPAY_GATEWAY';
        const canConfirm = !gatewayPayment && isStaff && payment.paymentStatus === 'UNPAID' && payment.orderStatus === 'PENDING';
        const canRefund = isStaff && payment.paymentStatus === 'REFUND_PENDING';
        const qr = payment.qrImageDataUrl && /^data:image\/png;base64,[A-Za-z0-9+/=]+$/.test(payment.qrImageDataUrl)
            ? `<img class="payment-qr" src="${payment.qrImageDataUrl}" alt="Mã QR chuyển khoản cho đơn ${escapeHtml(payment.orderNumber)}" width="280" height="280">` : '';
        return `<section class="payment-panel" aria-label="Thanh toán chuyển khoản QR">
            <div><h3>Thanh toán QR · ${escapeHtml(paymentLabel(payment.paymentStatus))}</h3>
                ${gatewayPayment ? '<p>Thanh toán an toàn qua cổng SePay. Trạng thái đơn sẽ tự cập nhật sau khi SePay xác nhận giao dịch.</p>' : `
                <p>Ngân hàng: <b>${escapeHtml(payment.bankName)}</b><br>Chủ tài khoản: <b>${escapeHtml(payment.accountName)}</b></p>
                <div class="payment-copy-row"><span>Số tài khoản: <b>${escapeHtml(payment.accountNumber)}</b></span>
                    <button type="button" class="btn btn--outline btn--sm" data-copy-payment="${escapeHtml(payment.accountNumber)}">Sao chép STK</button></div>
                <div class="payment-copy-row"><span>Số tiền: <b>${formatCurrency(payment.amount)}</b></span>
                    <button type="button" class="btn btn--outline btn--sm" data-copy-payment="${payment.amount}">Sao chép số tiền</button></div>
                <div class="payment-copy-row"><span>Nội dung: <b>${escapeHtml(payment.transferReference)}</b></span>
                    <button type="button" class="btn btn--outline btn--sm" data-copy-payment="${escapeHtml(payment.transferReference)}">Sao chép nội dung</button></div>`}
                ${qr ? `<p>Quét bằng ứng dụng ngân hàng, kiểm tra người nhận và chuyển đúng số tiền, đúng nội dung trên.
                    ${payment.confirmationMode === 'AUTOMATIC' ? 'Hệ thống sẽ tự xác nhận sau khi nhận được thông báo giao dịch từ ngân hàng.' : 'Nhân viên sẽ xác nhận sau khi đối soát giao dịch.'}</p>` : ''}
                ${payment.orderStatus === 'CANCELLED' ? '<p>Đơn đã hủy. Vui lòng không chuyển tiền cho đơn này.</p>' : ''}
                ${payment.paymentStatus === 'REFUND_PENDING' ? '<p>Khoản tiền đã nhận đang chờ nhân viên hoàn lại và đối soát.</p>' : ''}
                ${gatewayPayment && payment.paymentStatus === 'UNPAID' && payment.orderStatus === 'PENDING' && !isStaff ? '<button type="button" class="btn btn--primary" id="checkout-sepay">Thanh toán qua SePay</button>' : ''}
                <button type="button" class="btn btn--outline btn--sm" id="refresh-qr-payment">Kiểm tra trạng thái</button>
            </div>
            ${qr ? `<div class="payment-qr-wrap">${qr}</div>` : ''}
            ${canConfirm || canRefund ? `<form id="reconcile-qr-payment" class="form payment-reconcile" data-refund="${canRefund}">
                <h4>${canRefund ? 'Ghi nhận khoản hoàn tiền đã chuyển' : 'Đối soát tiền đã nhận'}</h4>
                <label class="field"><span class="field__label">Mã giao dịch ngân hàng *</span>
                    <input name="bankTransactionId" required minlength="4" maxlength="100" pattern="[A-Za-z0-9][A-Za-z0-9./_-]{3,99}" autocomplete="off"></label>
                <label class="field"><span class="field__label">Số tiền thực tế trên sao kê (VND) *</span>
                    <input name="amount" type="number" min="1" step="1" required inputmode="numeric"></label>
                <label><input type="checkbox" required> ${canRefund ? 'Tôi đã thực hiện hoàn tiền tại ngân hàng và kiểm tra giao dịch.' : 'Tôi đã kiểm tra sao kê và nhận đủ tiền đúng nội dung của đơn này.'}</label>
                <div class="form__error" id="qr-payment-error" hidden></div>
                <button type="submit" class="btn btn--primary">${canRefund ? 'Xác nhận đã hoàn tiền' : 'Xác nhận đã nhận tiền'}</button>
            </form>` : ''}
            ${payment.receipts?.length ? `<div class="payment-receipts"><h4>Lịch sử đối soát</h4>${payment.receipts.map(receipt =>
                `<p>${receipt.kind === 'REFUND' ? 'Đã hoàn' : 'Đã nhận'} ${formatCurrency(receipt.amount)} · ${receipt.automaticallyConfirmed ? 'xác nhận tự động' : 'nhân viên xác nhận'} · Mã giao dịch <b>${escapeHtml(receipt.bankTransactionId)}</b> · ${formatDate(receipt.confirmedAt)}</p>`).join('')}</div>` : ''}
        </section>`;
    }

    function bindPaymentActions(orderId, payment) {
        document.querySelectorAll('[data-copy-payment]').forEach(button => button.addEventListener('click', async () => {
            try { await navigator.clipboard.writeText(button.dataset.copyPayment); UI.toast('Đã sao chép.', 'success'); }
            catch { UI.toast('Không sao chép được. Vui lòng chọn và sao chép nội dung hiển thị.', 'error'); }
        }));
        const refresh = document.getElementById('refresh-qr-payment');
        refresh?.addEventListener('click', async () => {
            refresh.disabled = true;
            try { await orderDetail(new URLSearchParams({ id: orderId })); }
            catch (error) { UI.toast(error.message, 'error'); refresh.disabled = false; }
        });
        document.getElementById('checkout-sepay')?.addEventListener('click', async event => {
            const button = event.currentTarget;
            button.disabled = true;
            try {
                const checkout = await Api.order.sepayCheckout(orderId);
                const expectedHost = checkout.actionUrl === 'https://pay.sepay.vn/v1/checkout/init'
                    || checkout.actionUrl === 'https://pay-sandbox.sepay.vn/v1/checkout/init';
                if (!expectedHost || !checkout.fields || typeof checkout.fields !== 'object')
                    throw new Error('Thông tin checkout SePay không hợp lệ.');
                const form = document.createElement('form');
                form.method = 'POST';
                form.action = checkout.actionUrl;
                Object.entries(checkout.fields).forEach(([name, value]) => {
                    const input = document.createElement('input');
                    input.type = 'hidden'; input.name = name; input.value = String(value);
                    form.appendChild(input);
                });
                document.body.appendChild(form);
                form.submit();
            } catch (error) { UI.toast(error.message, 'error'); button.disabled = false; }
        });
        const form = document.getElementById('reconcile-qr-payment');
        form?.addEventListener('submit', async event => {
            event.preventDefault();
            const submit = form.querySelector('button[type="submit"]');
            const errorBox = document.getElementById('qr-payment-error');
            submit.disabled = true;
            try {
                const amount = Number(form.amount.value);
                if (!Number.isSafeInteger(amount) || amount <= 0) throw new Error('Nhập số tiền VND nguyên hợp lệ.');
                const payload = { amount, bankTransactionId: form.bankTransactionId.value.trim() };
                if (form.dataset.refund === 'true') await Api.admin.confirmRefund(orderId, payload);
                else await Api.admin.confirmPayment(orderId, payload);
                UI.toast('Đã ghi nhận đối soát.', 'success');
                await orderDetail(new URLSearchParams({ id: orderId }));
            } catch (error) { errorBox.hidden = false; errorBox.textContent = error.message; submit.disabled = false; }
        });
    }

    async function loadQrPaymentQueue(status = 'UNPAID', page = 1) {
        const container = document.getElementById('qr-payment-queue');
        if (!container) return;
        try {
            const result = await Api.admin.qrPayments({ status, page, pageSize: 20 });
            container.innerHTML = `<h4>Đối soát thanh toán QR (${result.totalCount} đơn)</h4>
                <label class="field"><span class="field__label">Trạng thái thanh toán</span><select id="qr-payment-status">${['UNPAID', 'PAID', 'REFUND_PENDING', 'REFUNDED'].map(value =>
                    `<option value="${value}" ${value === status ? 'selected' : ''}>${paymentLabel(value)}</option>`).join('')}</select></label>
                ${result.items.length ? `<div class="payment-table-wrap"><table class="data-table"><thead><tr><th>Đơn hàng</th><th>Số tiền</th><th>Nội dung chuyển khoản</th><th>Thao tác</th></tr></thead><tbody>
                    ${result.items.map(item => `<tr><td>${escapeHtml(item.orderNumber)}</td><td>${formatCurrency(item.amount)}</td><td>${escapeHtml(item.transferReference)}</td>
                        <td><a class="btn btn--outline btn--sm" href="#/don-hang/${item.orderId}">Xem / đối soát</a></td></tr>`).join('')}</tbody></table></div>` : '<p>Không có đơn ở trạng thái này.</p>'}
                <div class="payment-copy-row"><button id="qr-queue-prev" class="btn btn--outline btn--sm" ${result.hasPreviousPage ? '' : 'disabled'}>Trang trước</button>
                    <span>Trang ${result.page} / ${Math.max(1, result.totalPages)}</span><button id="qr-queue-next" class="btn btn--outline btn--sm" ${result.hasNextPage ? '' : 'disabled'}>Trang sau</button></div>`;
            document.getElementById('qr-payment-status').addEventListener('change', event => loadQrPaymentQueue(event.target.value));
            document.getElementById('qr-queue-prev').addEventListener('click', () => loadQrPaymentQueue(status, page - 1));
            document.getElementById('qr-queue-next').addEventListener('click', () => loadQrPaymentQueue(status, page + 1));
        } catch (error) { container.innerHTML = `<p class="form__error">Không tải được danh sách QR: ${escapeHtml(error.message)}</p>`; }
    }

    /* ================= ACCOUNT ================= */

    async function account() {
        if (!Api.isAuthenticated()) {
            window.location.hash = '#/dang-nhap';
            return;
        }

        UI.loading('Đang tải thông tin tài khoản...');

        const [profile, addresses] = await Promise.all([
            Api.auth.profile(),
            Api.auth.addresses().catch(() => [])
        ]);

        UI.render(`
            ${UI.breadcrumb([{ label: 'Trang chủ', href: '#/' }, { label: 'Tài khoản', href: '#/tai-khoan' }])}
            <div class="container" style="padding-bottom:40px">
                <div class="tabs">
                    <button class="is-active" data-tab="profile">Thông tin cá nhân</button>
                    <button data-tab="addresses">Địa chỉ nhận hàng</button>
                    <button data-tab="password">Đổi mật khẩu</button>
                    ${Api.isStaff() ? '<button data-tab="staff">Quản trị</button>' : ''}
                    <button type="button" class="tabs__logout" data-logout>Đăng xuất</button>
                </div>

                <div id="tab-profile" class="tab-panel">
                    <div class="panel">
                        <div class="panel__head">Thông tin tài khoản</div>
                        <div class="panel__body">
                            <p><a href="#/xac-minh-so">Xác minh số điện thoại cho khôi phục SMS</a></p>
                            ${profile.role === 'ADMIN' ? '<p><a href="#/quan-ly-khach-hang">Quản lý khách hàng</a> · <a href="#/nhat-ky-quan-tri">Nhật ký quản trị</a></p>' : ''}
                            <form class="form" id="profile-form">
                                <div class="form__grid-2">
                                    <label class="field"><span class="field__label">Email</span><input value="${escapeHtml(profile.email)}" disabled></label>
                                    <label class="field"><span class="field__label">Vai trò</span><input value="${escapeHtml(profile.role)}" disabled></label>
                                </div>
                                <label class="field"><span class="field__label">Họ và tên</span><input name="fullName" required value="${escapeHtml(profile.fullName || '')}"></label>
                                <label class="field"><span class="field__label">Số điện thoại</span><input name="phone" value="${escapeHtml(profile.phone || '')}" placeholder="0912345678"></label>
                                <div class="form__error" id="profile-error" hidden></div>
                                <button class="btn btn--primary" type="submit" style="align-self:flex-start">Lưu thay đổi</button>
                            </form>
                        </div>
                    </div>
                </div>

                <div id="tab-addresses" class="tab-panel" hidden>
                    <div class="panel">
                        <div class="panel__head">Địa chỉ nhận hàng</div>
                        <div class="panel__body">
                            ${addresses.length
                                ? `<div class="info-grid">${addresses.map(address => `
                                    <div class="info-tile">
                                        <b>${escapeHtml(address.receiverName)}</b>
                                        <span>${escapeHtml(address.receiverPhone)}</span>
                                        <span>${escapeHtml(address.addressText)}</span>
                                        <div>
                                            <button class="btn btn--outline" type="button" data-edit-address="${address.id}">Sửa</button>
                                            <button class="btn btn--outline" type="button" data-delete-address="${address.id}">Xóa</button>
                                        </div>
                                    </div>`).join('')}</div>`
                                : '<p style="font-size:13.5px;color:var(--ink-soft)">Bạn chưa có địa chỉ nào. Thêm địa chỉ để checkout nhanh hơn.</p>'}
                            <form class="form" id="address-form" style="margin-top:16px">
                                <input type="hidden" name="addressId">
                                <button class="btn btn--outline" type="button" id="cancel-address-edit" hidden>Hủy sửa</button>
                                <div class="form__grid-2">
                                    <label class="field"><span class="field__label">Người nhận *</span><input name="receiverName" required></label>
                                    <label class="field"><span class="field__label">Số điện thoại *</span><input name="receiverPhone" required></label>
                                </div>
                                <label class="field"><span class="field__label">Địa chỉ *</span><textarea name="addressText" rows="2" required></textarea></label>
                                <button class="btn btn--primary" type="submit" style="align-self:flex-start">Thêm địa chỉ</button>
                            </form>
                        </div>
                    </div>
                </div>

                <div id="tab-password" class="tab-panel" hidden>
                    <div class="panel" style="max-width:460px">
                        <div class="panel__head">Đổi mật khẩu</div>
                        <div class="panel__body">
                            <form class="form" id="password-form">
                                <label class="field"><span class="field__label">Mật khẩu hiện tại *</span><input type="password" name="currentPassword" required autocomplete="current-password"></label>
                                <label class="field">
                                    <span class="field__label">Mật khẩu mới *</span>
                                    <input type="password" name="newPassword" required minlength="8" autocomplete="new-password">
                                    <span class="field__hint">Tối thiểu 8 ký tự, gồm chữ và số.</span>
                                </label>
                                <div class="form__error" id="password-error" hidden></div>
                                <button class="btn btn--primary" type="submit" style="align-self:flex-start">Đổi mật khẩu</button>
                            </form>
                        </div>
                    </div>
                </div>

                ${Api.isStaff() ? `
                <div id="tab-staff" class="tab-panel" hidden>
                    <div class="panel">
                        <div class="panel__head">Bảng điều khiển nhân viên</div>
                        <div class="panel__body" id="staff-dashboard">
                            <div class="loading"><div class="spinner"></div><span>Đang tải dữ liệu...</span></div>
                        </div>
                    </div>
                </div>` : ''}
            </div>`);

        bindTabs();

        document.getElementById('profile-form').addEventListener('submit', async event => {
            event.preventDefault();
            const form = event.target;
            const errorBox = document.getElementById('profile-error');
            try {
                await Api.auth.updateProfile({ fullName: form.fullName.value.trim(), phone: form.phone.value.trim() || null });
                UI.toast('Cập nhật hồ sơ thành công.', 'success');
                errorBox.hidden = true;
            } catch (error) {
                errorBox.hidden = false;
                errorBox.textContent = error.message;
            }
        });

        document.getElementById('address-form').addEventListener('submit', async event => {
            event.preventDefault();
            const form = event.target;
            try {
                const button = form.querySelector('[type="submit"]');
                button.disabled = true;
                try {
                    const payload = {
                        receiverName: form.receiverName.value.trim(),
                        receiverPhone: form.receiverPhone.value.trim(),
                        addressText: form.addressText.value.trim()
                    };
                    if (form.addressId.value) await Api.auth.updateAddress(form.addressId.value, payload);
                    else await Api.auth.addAddress(payload);
                    UI.toast('Lưu địa chỉ thành công.', 'success');
                    await account();
                    document.querySelector('[data-tab="addresses"]')?.click();
                } finally { button.disabled = false; }
            } catch (error) {
                UI.toast(error.message, 'error');
            }
        });

        const addressForm = document.getElementById('address-form');
        document.getElementById('cancel-address-edit').addEventListener('click', () => {
            addressForm.reset();
            addressForm.addressId.value = '';
            document.getElementById('cancel-address-edit').hidden = true;
            addressForm.querySelector('[type="submit"]').textContent = 'Thêm địa chỉ';
        });
        document.querySelectorAll('[data-edit-address]').forEach(button => button.addEventListener('click', () => {
            const address = addresses.find(item => String(item.id) === button.dataset.editAddress);
            if (!address) return;
            addressForm.addressId.value = address.id;
            addressForm.receiverName.value = address.receiverName;
            addressForm.receiverPhone.value = address.receiverPhone;
            addressForm.addressText.value = address.addressText;
            addressForm.querySelector('[type="submit"]').textContent = 'Lưu địa chỉ';
            document.getElementById('cancel-address-edit').hidden = false;
        }));
        document.querySelectorAll('[data-delete-address]').forEach(button => button.addEventListener('click', async () => {
            if (!window.confirm('Xóa địa chỉ nhận hàng này?')) return;
            button.disabled = true;
            try {
                await Api.auth.deleteAddress(button.dataset.deleteAddress);
                await account();
                document.querySelector('[data-tab="addresses"]')?.click();
                UI.toast('Xóa địa chỉ thành công.', 'success');
            } catch (error) { UI.toast(error.message, 'error'); }
            finally { button.disabled = false; }
        }));

        document.getElementById('password-form').addEventListener('submit', async event => {
            event.preventDefault();
            const form = event.target;
            const errorBox = document.getElementById('password-error');
            try {
                await Api.auth.changePassword(form.currentPassword.value, form.newPassword.value);
                errorBox.hidden = true;
                form.reset();
                UI.toast('Đổi mật khẩu thành công. Mọi phiên đã bị thu hồi, vui lòng đăng nhập lại.', 'success');
                window.location.hash = '#/dang-nhap';
            } catch (error) {
                errorBox.hidden = false;
                errorBox.textContent = error.message;
            }
        });

        if (Api.isStaff()) {
            loadStaffDashboard();
        }
    }

    function bindTabs() {
        document.querySelectorAll('.tabs button').forEach(button => button.addEventListener('click', () => {
            document.querySelectorAll('.tabs button').forEach(item => item.classList.remove('is-active'));
            document.querySelectorAll('.tab-panel').forEach(panel => { panel.hidden = true; });
            button.classList.add('is-active');
            const panel = document.getElementById(`tab-${button.dataset.tab}`);
            if (panel) panel.hidden = false;
        }));
    }

    async function loadStaffDashboard() {
        const container = document.getElementById('staff-dashboard');
        if (!container) return;
        try {
            const report = await Api.admin.dashboard();
            container.innerHTML = `
                <div class="admin-stats">
                    <div class="admin-stat"><b>${formatCurrency(report.revenue.totalRevenue)}</b><span>Doanh thu đã thu</span></div>
                    <div class="admin-stat"><b>${report.totalOrders}</b><span>Tổng đơn hàng</span></div>
                    <div class="admin-stat"><b>${report.revenue.deliveredOrderCount}</b><span>Đơn giao thành công đã thu tiền</span></div>
                    <div class="admin-stat"><b>${report.lowStockItems.length}</b><span>SKU tồn kho thấp</span></div>
                </div>
                <div id="qr-payment-queue"></div>
                <h4>Đơn hàng theo trạng thái</h4>
                <table class="data-table"><thead><tr><th>Trạng thái</th><th>Số đơn</th></tr></thead><tbody>
                    ${Object.entries(report.orderCountsByStatus).map(([status, count]) => `<tr><td>${escapeHtml(status)}</td><td>${count}</td></tr>`).join('')}
                </tbody></table>
                <h4>SKU tồn kho thấp</h4>
                ${report.lowStockItems.length ? `<table class="data-table"><thead><tr><th>Phiên bản</th><th>Tồn khả dụng</th></tr></thead><tbody>
                    ${report.lowStockItems.map(stock => `<tr><td>#${stock.productVariantId}</td><td>${stock.stockQuantity}</td></tr>`).join('')}
                </tbody></table>` : '<p>Không có SKU tồn kho thấp.</p>'}`;
            await loadQrPaymentQueue();
        } catch (error) {
            container.innerHTML = `<p role="alert">${escapeHtml(error.message)}</p>`;
        }
        // Staff may see reports; only admins receive account administration controls.
        if (Api.getUser()?.role === 'ADMIN') {
            container.insertAdjacentHTML('beforeend', '<div id="staff-management"></div>');
            await loadStaffManagement();
        }
    }

    async function loadStaffManagement(query = {}) {
        const container = document.getElementById('staff-management');
        if (!container) return;
        const filters = { page: 1, pageSize: 10, ...query };
        container.innerHTML = '<p>Đang tải tài khoản nhân viên...</p>';
        try {
            const result = await Api.admin.staff(filters);
            const actorId = String(Api.getUser()?.id);
            container.innerHTML = `
                <h4 style="margin-top:24px">Quản lý tài khoản nhân viên</h4>
                <form class="form" id="staff-filter-form">
                    <label class="field"><span class="field__label">Tìm tên hoặc email</span><input name="search" maxlength="254" value="${escapeHtml(filters.search || '')}"></label>
                    <label class="field"><span class="field__label">Vai trò</span><select name="role"><option value="">Tất cả</option><option value="STAFF">STAFF</option><option value="ADMIN">ADMIN</option></select></label>
                    <label class="field"><span class="field__label">Trạng thái</span><select name="isActive"><option value="">Tất cả</option><option value="true">Hoạt động</option><option value="false">Đã khóa</option></select></label>
                    <button class="btn btn--outline" type="submit">Lọc tài khoản</button>
                </form>
                ${result.items.length ? `<div style="overflow-x:auto"><table class="data-table"><thead><tr><th>Họ tên / email</th><th>Vai trò</th><th>Trạng thái</th><th>Thao tác</th></tr></thead><tbody>
                    ${result.items.map(user => `<tr>
                        <td>${escapeHtml(user.fullName)}<br>${escapeHtml(user.email)}</td>
                        <td><select aria-label="Vai trò của ${escapeHtml(user.email)}" data-staff-role="${user.id}" ${String(user.id) === actorId ? 'disabled' : ''}>
                            <option value="STAFF" ${user.role === 'STAFF' ? 'selected' : ''}>STAFF</option>
                            <option value="ADMIN" ${user.role === 'ADMIN' ? 'selected' : ''}>ADMIN</option></select></td>
                        <td>${user.isActive ? 'Hoạt động' : 'Đã khóa'}</td>
                        <td><button class="btn btn--outline" type="button" data-staff-lock="${user.id}" data-locked="${user.isActive}" ${String(user.id) === actorId ? 'disabled' : ''}>${user.isActive ? 'Khóa' : 'Mở khóa'}</button>
                        <button class="btn btn--outline" type="button" data-staff-reset="${user.id}">Đặt mật khẩu</button></td>
                    </tr>`).join('')}
                </tbody></table></div>` : '<p>Không có tài khoản phù hợp.</p>'}
                <p>Trang ${result.page} · Tổng ${result.totalCount} tài khoản</p>
                <button class="btn btn--outline" type="button" id="staff-prev" ${result.page <= 1 ? 'disabled' : ''}>Trang trước</button>
                <button class="btn btn--outline" type="button" id="staff-next" ${result.page * result.pageSize >= result.totalCount ? 'disabled' : ''}>Trang sau</button>
                <form class="form" id="staff-reset-form" hidden style="margin-top:16px">
                    <input type="hidden" name="userId">
                    <b id="staff-reset-label"></b>
                    <label class="field"><span class="field__label">Mật khẩu mới</span><input type="password" name="newPassword" required minlength="8" maxlength="72" autocomplete="new-password"></label>
                    <button class="btn btn--primary" type="submit">Đặt lại mật khẩu</button>
                    <button class="btn btn--outline" type="button" id="staff-reset-cancel">Hủy</button>
                </form>
                <details style="margin-top:24px"><summary>Tạo tài khoản nhân viên</summary>
                    <form class="form" id="staff-create-form" style="margin-top:16px">
                        <label class="field"><span class="field__label">Họ tên</span><input name="fullName" required maxlength="100"></label>
                        <label class="field"><span class="field__label">Email</span><input name="email" type="email" required maxlength="254"></label>
                        <label class="field"><span class="field__label">Điện thoại</span><input name="phone" maxlength="20"></label>
                        <label class="field"><span class="field__label">Vai trò</span><select name="role"><option value="STAFF">STAFF</option><option value="ADMIN">ADMIN</option></select></label>
                        <label class="field"><span class="field__label">Mật khẩu</span><input type="password" name="password" required minlength="8" maxlength="72" autocomplete="new-password"></label>
                        <button class="btn btn--primary" type="submit">Tạo tài khoản</button>
                    </form>
                </details>`;
            const filterForm = document.getElementById('staff-filter-form');
            filterForm.role.value = filters.role || '';
            filterForm.isActive.value = filters.isActive ?? '';
            filterForm.addEventListener('submit', event => {
                event.preventDefault();
                const values = { search: filterForm.search.value.trim(), role: filterForm.role.value, isActive: filterForm.isActive.value };
                Object.keys(values).forEach(key => { if (values[key] === '') delete values[key]; });
                loadStaffManagement(values);
            });
            document.getElementById('staff-prev').addEventListener('click', () => loadStaffManagement({ ...filters, page: result.page - 1 }));
            document.getElementById('staff-next').addEventListener('click', () => loadStaffManagement({ ...filters, page: result.page + 1 }));
            const perform = async (button, operation) => {
                button.disabled = true;
                try {
                    await operation();
                    UI.toast('Cập nhật tài khoản thành công.', 'success');
                } catch (error) { UI.toast(error.message, 'error'); }
                finally { await loadStaffManagement(filters); }
            };
            container.querySelectorAll('[data-staff-role]').forEach(select => select.addEventListener('change', () => {
                if (!window.confirm('Đổi quyền sẽ thu hồi mọi phiên của tài khoản này. Tiếp tục?')) {
                    loadStaffManagement(filters);
                    return;
                }
                perform(select, () => Api.admin.changeRole(select.dataset.staffRole, select.value));
            }));
            container.querySelectorAll('[data-staff-lock]').forEach(button => button.addEventListener('click', () => {
                if (window.confirm('Thay đổi trạng thái tài khoản này?'))
                    perform(button, () => Api.admin.lockAccount(button.dataset.staffLock, button.dataset.locked === 'true', null));
            }));
            const resetForm = document.getElementById('staff-reset-form');
            container.querySelectorAll('[data-staff-reset]').forEach(button => button.addEventListener('click', () => {
                resetForm.reset();
                resetForm.userId.value = button.dataset.staffReset;
                document.getElementById('staff-reset-label').textContent = 'Đặt lại mật khẩu cho tài khoản #' + button.dataset.staffReset;
                resetForm.hidden = false;
            }));
            document.getElementById('staff-reset-cancel').addEventListener('click', () => { resetForm.reset(); resetForm.hidden = true; });
            resetForm.addEventListener('submit', async event => {
                event.preventDefault();
                const button = resetForm.querySelector('[type="submit"]');
                button.disabled = true;
                try {
                    await Api.admin.resetPassword(resetForm.userId.value, resetForm.newPassword.value);
                    resetForm.newPassword.value = '';
                    if (resetForm.userId.value === actorId) {
                        Api.setSession(null, null);
                        window.location.hash = '#/dang-nhap';
                    } else await loadStaffManagement(filters);
                    UI.toast('Mật khẩu đã được đặt lại. Các phiên của tài khoản đã bị thu hồi.', 'success');
                } catch (error) { UI.toast(error.message, 'error'); }
                finally { button.disabled = false; }
            });
            const createForm = document.getElementById('staff-create-form');
            createForm.addEventListener('submit', async event => {
                event.preventDefault();
                const button = createForm.querySelector('[type="submit"]');
                button.disabled = true;
                try {
                    await Api.admin.createStaff({
                        fullName: createForm.fullName.value.trim(), email: createForm.email.value.trim(),
                        phone: createForm.phone.value.trim() || null, role: createForm.role.value, password: createForm.password.value
                    });
                    createForm.reset();
                    UI.toast('Tạo tài khoản thành công.', 'success');
                    await loadStaffManagement(filters);
                } catch (error) { UI.toast(error.message, 'error'); }
                finally { button.disabled = false; }
            });
        } catch (error) {
            container.innerHTML = `<p role="alert">${escapeHtml(error.message)}</p>`;
        }
    }

    /* ================= AUTH PAGES ================= */

    function login() {
        if (Api.isAuthenticated()) {
            window.location.hash = '#/tai-khoan';
            return;
        }
        UI.render(`
            <div class="container">
                <div class="auth-card">
                    <h2>Đăng nhập</h2>
                    <p>Đăng nhập để theo dõi đơn hàng và sử dụng giỏ hàng.</p>
                    <form class="form" id="login-form">
                        <label class="field"><span class="field__label">Email</span><input type="email" name="email" required placeholder="ban@email.com" autocomplete="username"></label>
                        <label class="field"><span class="field__label">Mật khẩu</span><input type="password" name="password" required placeholder="••••••••" autocomplete="current-password"></label>
                        <div class="form__error" id="login-error" hidden></div>
                        <a href="#/quen-mat-khau">Quên mật khẩu?</a>
                        <button class="btn btn--primary btn--block" type="submit">Đăng nhập</button>
                        <p class="form__hint">Chưa có tài khoản? <a href="#/dang-ky">Đăng ký ngay</a></p>
                    </form>
                </div>
            </div>`);

        addPasswordToggles(document.getElementById('login-form'));

        document.getElementById('login-form').addEventListener('submit', async event => {
            event.preventDefault();
            const form = event.target;
            const errorBox = document.getElementById('login-error');
            const button = form.querySelector('button[type="submit"]');
            button.disabled = true;
            try {
                await Api.auth.login(form.email.value.trim(), form.password.value);
                UI.toast('Đăng nhập thành công.', 'success');
                window.location.hash = App.afterLoginHash();
            } catch (error) {
                errorBox.hidden = false;
                errorBox.textContent = formatAuthError(error);
                button.disabled = false;
            }
        });
    }

    /** Gộp thông báo lỗi tổng và lỗi từng trường (nếu server trả fieldErrors). */
    function formatAuthError(error) {
        const fields = error && error.fieldErrors ? Object.values(error.fieldErrors).flat() : [];
        return fields.length ? `${error.message} ${fields.join(' ')}` : (error.message || 'Đã có lỗi xảy ra.');
    }

    /** Thêm nút hiện/ẩn mật khẩu cho mọi ô password trong form. */
    function addPasswordToggles(form) {
        form.querySelectorAll('input[type="password"]').forEach(input => {
            const wrap = document.createElement('div');
            wrap.className = 'password-wrap';
            input.replaceWith(wrap);
            wrap.appendChild(input);
            const toggle = document.createElement('button');
            toggle.type = 'button';
            toggle.className = 'password-toggle';
            toggle.textContent = 'Hiện';
            toggle.setAttribute('aria-label', 'Hiện mật khẩu');
            toggle.addEventListener('click', () => {
                const show = input.type === 'password';
                input.type = show ? 'text' : 'password';
                toggle.textContent = show ? 'Ẩn' : 'Hiện';
                toggle.setAttribute('aria-label', show ? 'Ẩn mật khẩu' : 'Hiện mật khẩu');
            });
            wrap.appendChild(toggle);
        });
    }

    /* Quy tắc kiểm tra dữ liệu chuẩn Việt Nam (khớp với validator phía API). */
    const VN_RULES = {
        name: /^\p{L}[\p{L}\s.'’-]*$/u,
        phone: /^(0|\+84|84)(3|5|7|8|9)\d{8}$/,
        email: /^[^\s@]+@[^\s@]+\.[^\s@]{2,}$/
    };

    /** Trả về chuỗi lỗi (hoặc '') cho từng trường của form đăng ký. */
    function validateRegisterField(name, form) {
        const value = form[name].value;
        switch (name) {
            case 'fullName': {
                const text = value.trim().replace(/\s+/g, ' ');
                if (!text) return 'Vui lòng nhập họ và tên.';
                if (text.length < 2 || text.length > 100) return 'Họ và tên từ 2 đến 100 ký tự.';
                if (!VN_RULES.name.test(text)) return 'Họ và tên chỉ gồm chữ cái, không chứa số hoặc ký tự đặc biệt.';
                if (text.split(' ').length < 2) return 'Vui lòng nhập đầy đủ họ và tên (ít nhất 2 từ).';
                return '';
            }
            case 'email': {
                const text = value.trim();
                if (!text) return 'Vui lòng nhập email.';
                if (text.length > 254 || !VN_RULES.email.test(text)) return 'Email không hợp lệ. Ví dụ: ban@email.com';
                return '';
            }
            case 'phone': {
                const text = value.replace(/[\s.-]/g, '');
                if (!text) return 'Vui lòng nhập số điện thoại.';
                if (!VN_RULES.phone.test(text)) return 'Số điện thoại không hợp lệ (10 số, đầu 03/05/07/08/09). Ví dụ: 0912345678.';
                return '';
            }
            case 'password': {
                if (!value) return 'Vui lòng nhập mật khẩu.';
                if (value.length < 8) return 'Mật khẩu tối thiểu 8 ký tự.';
                if (value.length > 72) return 'Mật khẩu tối đa 72 ký tự.';
                if (/\s/.test(value)) return 'Mật khẩu không được chứa khoảng trắng.';
                if (!/[a-z]/.test(value) || !/[A-Z]/.test(value) || !/\d/.test(value)) return 'Mật khẩu phải có chữ hoa, chữ thường và số.';
                return '';
            }
            case 'confirmPassword':
                if (!value) return 'Vui lòng nhập lại mật khẩu.';
                return value === form.password.value ? '' : 'Mật khẩu nhập lại không khớp.';
            case 'agree':
                return form.agree.checked ? '' : 'Bạn cần đồng ý với điều khoản sử dụng và chính sách bảo mật.';
            default:
                return '';
        }
    }

    function register() {
        if (Api.isAuthenticated()) {
            window.location.hash = '#/tai-khoan';
            return;
        }
        const field = (label, inner, name) => `
            <label class="field">
                <span class="field__label">${label}</span>
                ${inner}
                <span class="field__error" data-error-for="${name}" hidden></span>
            </label>`;
        UI.render(`
            <div class="container">
                <div class="auth-card">
                    <h2>Đăng ký tài khoản</h2>
                    <p>Tạo tài khoản để mua sắm nhanh hơn và theo dõi đơn hàng.</p>
                    <form class="form" id="register-form" novalidate>
                        ${field('Họ và tên *', '<input name="fullName" maxlength="100" placeholder="Nguyễn Văn A" autocomplete="name">', 'fullName')}
                        ${field('Email *', '<input type="email" name="email" maxlength="254" placeholder="ban@email.com" autocomplete="username">', 'email')}
                        ${field('Số điện thoại *', '<input type="tel" name="phone" inputmode="numeric" maxlength="14" placeholder="0912345678" autocomplete="tel">', 'phone')}
                        ${field('Mật khẩu *', '<input type="password" name="password" maxlength="72" placeholder="••••••••" autocomplete="new-password"><span class="field__hint">Tối thiểu 8 ký tự, gồm chữ hoa, chữ thường và số.</span>', 'password')}
                        ${field('Nhập lại mật khẩu *', '<input type="password" name="confirmPassword" maxlength="72" placeholder="••••••••" autocomplete="new-password">', 'confirmPassword')}
                        <label class="field" style="flex-direction:row;align-items:flex-start;gap:8px">
                            <input type="checkbox" name="agree" style="margin-top:3px">
                            <span style="font-size:13px">Tôi đã đọc và đồng ý với <a href="#/lien-he">Điều khoản sử dụng</a> và <a href="#/lien-he">Chính sách bảo mật</a>.</span>
                        </label>
                        <span class="field__error" data-error-for="agree" hidden></span>
                        <div class="form__error" id="register-error" hidden></div>
                        <button class="btn btn--primary btn--block" type="submit">Đăng ký</button>
                        <p class="form__hint">Đã có tài khoản? <a href="#/dang-nhap">Đăng nhập</a></p>
                    </form>
                </div>
            </div>`);

        const form = document.getElementById('register-form');
        addPasswordToggles(form);

        const names = ['fullName', 'email', 'phone', 'password', 'confirmPassword', 'agree'];
        const showError = (name, message) => {
            const box = form.querySelector(`[data-error-for="${name}"]`);
            box.hidden = !message;
            box.textContent = message;
            form[name].setAttribute('aria-invalid', message ? 'true' : 'false');
        };
        names.forEach(name => {
            const input = form[name];
            input.addEventListener('blur', () => { if (name !== 'agree') showError(name, validateRegisterField(name, form)); });
            input.addEventListener('change', () => showError(name, validateRegisterField(name, form)));
            // Chỉ cho gõ số, +, khoảng trắng, chấm, gạch ngang vào ô điện thoại.
            if (name === 'phone') input.addEventListener('input', () => { input.value = input.value.replace(/[^\d+\s.-]/g, ''); });
        });

        form.addEventListener('submit', async event => {
            event.preventDefault();
            const errorBox = document.getElementById('register-error');
            errorBox.hidden = true;
            let firstInvalid = null;
            names.forEach(name => {
                const message = validateRegisterField(name, form);
                showError(name, message);
                if (message && !firstInvalid) firstInvalid = form[name];
            });
            if (firstInvalid) { firstInvalid.focus(); return; }

            const button = form.querySelector('button[type="submit"]');
            button.disabled = true;
            try {
                await Api.auth.register({
                    fullName: form.fullName.value.trim().replace(/\s+/g, ' '),
                    email: form.email.value.trim(),
                    password: form.password.value,
                    phone: form.phone.value.replace(/[\s.-]/g, '')
                });
                UI.toast('Đăng ký tài khoản thành công.', 'success');
                window.location.hash = App.afterLoginHash();
            } catch (error) {
                errorBox.hidden = false;
                errorBox.textContent = formatAuthError(error);
                button.disabled = false;
            }
        });
    }

    /* ================= FLASH SALE ================= */

    /** Khối flash sale ở trang chủ: tải khung đang diễn ra, ẩn cả khối nếu chưa có sản phẩm. */
    async function loadHomeFlashSale() {
        const holder = document.getElementById('home-flash-sale');
        if (!holder) return;
        const wrapper = holder.closest('section');
        try {
            const sale = await Api.flashSale.get();
            const html = UI.flashSaleSection(sale);
            if (!html) {
                if (wrapper) wrapper.hidden = true;
                return;
            }
            if (wrapper) wrapper.hidden = false;
            holder.innerHTML = html;
            UI.bindCountdown(holder, UI.flashTime(sale, sale.selected.endsAt), loadHomeFlashSale);
        } catch (error) {
            if (wrapper) wrapper.hidden = true;
        }
    }

    function pad2(value) {
        return String(value).padStart(2, '0');
    }

    async function flashSalePage() {
        UI.loading('Đang tải chương trình flash sale...');

        const draw = async (slot, announceStart = false) => {
            let sale;
            try {
                sale = await Api.flashSale.get(slot);
            } catch (error) {
                UI.render(`<div class="container" style="padding:40px 0"><p style="color:var(--brand)">${escapeHtml(error.message)}</p></div>`);
                return;
            }

            const selected = sale.selected;
            const ongoing = selected.status === 'ONGOING';
            const target = UI.flashTime(sale, ongoing ? selected.endsAt : selected.startsAt);

            UI.render(`
                ${UI.breadcrumb([{ label: 'Trang chủ', href: '#/' }, { label: 'Flash sale', href: '#/flash-sale' }])}
                <div class="container" id="flash-page" style="padding-bottom:44px">
                    <div class="flash-sale" style="box-shadow:none;border:1px solid var(--line);margin-bottom:22px">
                        <div class="flash-sale__head">
                            <h3 class="flash-sale__title">⚡ Flash Sale ${pad2(selected.hour)}:00</h3>
                            <span class="flash-sale__sub">${ongoing ? 'Kết thúc sau' : 'Bắt đầu sau'}</span>
                            ${UI.countdownMarkup()}
                        </div>
                        <div class="flash-tabs" role="tablist">
                            ${sale.slots.map(item => `
                                <button type="button" role="tab" class="flash-tab${item.hour === selected.hour ? ' is-active' : ''}" data-slot="${item.hour}">
                                    <b>${pad2(item.hour)}:00</b>
                                    <span>${item.status === 'ONGOING' ? 'Đang diễn ra' : 'Sắp diễn ra'}</span>
                                </button>`).join('')}
                        </div>
                    </div>
                    ${sale.items.length
                        ? `<div class="flash-grid">${sale.items.map(item => UI.flashCard(item, selected.status)).join('')}</div>`
                        : '<div class="empty-state" style="padding:40px 0;text-align:center;color:var(--ink-soft)">Chưa có sản phẩm trong khung giờ này.</div>'}
                    <div class="info-page" style="margin-top:22px">
                        <h2>Luật chương trình</h2>
                        <ul>
                            <li>Flash sale diễn ra 6 khung giờ mỗi ngày: 00:00, 09:00, 12:00, 15:00, 18:00 và 21:00. Mỗi khung kéo dài đến khung kế tiếp.</li>
                            <li>Mỗi tài khoản chỉ mua tối đa số sản phẩm ghi trên thẻ (thường là 01) cho mỗi sản phẩm trong mỗi khung giờ.</li>
                            <li>Số suất mỗi khung giới hạn; hết suất hoặc hết giờ, sản phẩm trở về giá bán thường.</li>
                            <li>Giá flash sale được chốt khi bạn đặt hàng, không chốt khi bỏ vào giỏ. Đơn bị huỷ sẽ hoàn lại suất.</li>
                            <li>Đơn hàng flash sale vẫn áp dụng chính sách đổi trả 30 ngày.</li>
                        </ul>
                    </div>
                </div>`);

            const page = document.getElementById('flash-page');

            page.querySelectorAll('[data-slot]').forEach(tab => tab.addEventListener('click', () => {
                const hour = Number(tab.dataset.slot);
                if (hour !== selected.hour) draw(hour);
            }));

            page.querySelectorAll('[data-remind]').forEach(button => button.addEventListener('click', async () => {
                if (!Api.isAuthenticated()) {
                    UI.toast('Vui lòng đăng nhập để đặt nhắc.', 'info');
                    window.location.hash = '#/dang-nhap';
                    return;
                }
                const turnOn = !button.classList.contains('is-on');
                button.disabled = true;
                try {
                    await Api.flashSale.setReminder(Number(button.dataset.remind), turnOn);
                    button.classList.toggle('is-on', turnOn);
                    button.textContent = turnOn ? '✔ Đã đặt nhắc' : '🔔 Nhắc tôi';
                    UI.toast(turnOn ? 'Đã lưu nhắc. Trang này sẽ báo khi flash sale bắt đầu.' : 'Đã bỏ nhắc.', 'success');
                } catch (error) {
                    UI.toast(error.message, 'error');
                } finally {
                    button.disabled = false;
                }
            }));

            if (announceStart && ongoing && sale.items.some(item => item.isReminded)) {
                UI.toast('⚡ Flash sale đã bắt đầu — sản phẩm bạn đặt nhắc đang mở bán!', 'success');
            }

            // Hết giờ khung này (hoặc khung sắp tới đã bắt đầu) → tải lại để sang khung mới.
            UI.bindCountdown(page, target, () => draw(ongoing ? null : selected.hour, !ongoing));
        };

        await draw(null);
    }

    function replaceCompareHash(ids) {
        const nextHash = ids.length ? `#/so-sanh?ids=${ids.join(',')}` : '#/so-sanh';
        if (window.location.hash !== nextHash) {
            history.replaceState(null, '', nextHash);
        }
    }

    async function comparePage(params) {
        UI.loading('Đang tải dữ liệu so sánh sản phẩm...');

        const rawIdsParam = params.get('ids');
        let targetIds = [];
        const notices = [];

        if (rawIdsParam === null) {
            targetIds = App.getCompareIds();
            if (targetIds.length) {
                replaceCompareHash(targetIds);
            }
        } else {
            const rawTokens = rawIdsParam.split(',').map(part => part.trim()).filter(Boolean);
            const normalized = App.normalizeCompareIds(rawTokens);
            const validUniqueTokens = new Set();
            let hadInvalid = false;

            for (const token of rawTokens) {
                const num = Number(token);
                if (!Number.isInteger(num) || num <= 0) {
                    hadInvalid = true;
                } else {
                    validUniqueTokens.add(num);
                }
            }

            if (hadInvalid) {
                notices.push('Một số mã sản phẩm trong liên kết không hợp lệ đã được bỏ qua.');
            }
            if (validUniqueTokens.size > 4) {
                notices.push('Hệ thống chỉ hỗ trợ so sánh tối đa 4 sản phẩm cùng lúc, đã chọn 4 sản phẩm đầu tiên.');
            }
            targetIds = normalized;
        }

        if (targetIds.length === 0) {
            if (rawIdsParam !== null) {
                App.setCompareIds([]);
                replaceCompareHash([]);
            }
            renderComparePageView([], notices);
            return;
        }

        const results = await Promise.all(targetIds.map(async id => {
            try {
                const product = await Api.catalog.product(id);
                return { id, product, notFound: false, error: null };
            } catch (error) {
                return { id, product: null, notFound: Boolean(error && error.status === 404), error };
            }
        }));

        const validProducts = results.filter(item => item.product).map(item => item.product);
        const missingIds = results.filter(item => item.notFound).map(item => item.id);
        const failedIds = results.filter(item => !item.product && !item.notFound).map(item => item.id);

        if (validProducts.length === 0 && failedIds.length > 0 && missingIds.length === 0) {
            UI.render(`
                ${UI.breadcrumb([{ label: 'Trang chủ', href: '#/' }, { label: 'So sánh', href: '#/so-sanh' }])}
                <div class="container" style="padding-bottom:40px">
                    <div class="info-page" style="text-align:center">
                        <h2>Không thể tải dữ liệu so sánh</h2>
                        <p>Đã xảy ra lỗi khi kết nối tới máy chủ danh mục. Vui lòng thử lại.</p>
                        <div style="display:flex;gap:10px;justify-content:center;flex-wrap:wrap">
                            <button class="btn btn--primary" type="button" id="btn-compare-retry">Thử lại</button>
                            <a class="btn btn--ghost" href="#/san-pham">Quay lại danh sách sản phẩm</a>
                        </div>
                    </div>
                </div>`);
            const retryBtn = document.getElementById('btn-compare-retry');
            if (retryBtn) {
                retryBtn.addEventListener('click', () => comparePage(params));
            }
            return;
        }

        if (missingIds.length > 0) {
            notices.push(`Sản phẩm mã ${missingIds.map(id => `#${id}`).join(', ')} không tồn tại hoặc đã ngừng kinh doanh nên đã được loại khỏi bảng so sánh.`);
        }
        if (failedIds.length > 0) {
            notices.push(`Không thể tải thông tin sản phẩm mã ${failedIds.map(id => `#${id}`).join(', ')}.`);
        }

        const validIds = validProducts.map(product => product.id);
        App.setCompareIds(validIds, validProducts);
        replaceCompareHash(validIds);

        renderComparePageView(validProducts, notices);
    }

    function renderComparePageView(validProducts, notices = []) {
        let currentProducts = [...validProducts];

        const renderHtml = () => {
            const noticesHtml = notices.length
                ? `<div class="compare-notices">${notices.map(msg => `<div class="compare-notice">⚠️ ${escapeHtml(msg)}</div>`).join('')}</div>`
                : '';

            if (currentProducts.length < 2) {
                const singleProduct = currentProducts.length === 1 ? currentProducts[0] : null;
                const singlePrice = singleProduct ? UI.getProductPriceSummary(singleProduct) : null;
                const singleImage = singleProduct ? UI.getProductMainImage(singleProduct) : '';
                const singleInitial = singleProduct ? (singleProduct.name || '?').trim().charAt(0).toUpperCase() : '?';

                const singlePreviewHtml = singleProduct ? `
                    <div class="compare-single-card">
                        <div class="compare-single-card__media">
                            ${singleImage
                                ? `<img src="${escapeHtml(singleImage)}" alt="${escapeHtml(singleProduct.name)}" onerror="this.hidden=true;this.nextElementSibling.hidden=false;">`
                                : ''}
                            <span class="compare-col-head__fallback" ${singleImage ? 'hidden' : ''}>${escapeHtml(singleInitial)}</span>
                        </div>
                        <div class="compare-single-card__body">
                            <span class="compare-single-card__badge">Đã giữ trong danh sách (1/4)</span>
                            <a class="compare-single-card__name" href="#/san-pham/${singleProduct.id}">${escapeHtml(singleProduct.name)}</a>
                            <div class="compare-single-card__price">${escapeHtml(singlePrice.text)}</div>
                        </div>
                        <button class="btn btn--ghost btn--sm" type="button" data-compare-remove-page="${singleProduct.id}">Bỏ chọn</button>
                    </div>` : '';

                UI.render(`
                    ${UI.breadcrumb([{ label: 'Trang chủ', href: '#/' }, { label: 'So sánh sản phẩm', href: '#/so-sanh' }])}
                    <div class="container" style="padding-bottom:40px">
                        ${noticesHtml}
                        <div class="info-page compare-empty">
                            <div class="empty-state__icon">⚖️</div>
                            <h2>So sánh thông số sản phẩm</h2>
                            <p class="compare-empty__message">Cần chọn ít nhất 2 sản phẩm để so sánh.</p>
                            ${singlePreviewHtml}
                            <div class="compare-empty__actions">
                                <a class="btn btn--primary" href="#/san-pham">Chọn sản phẩm để so sánh</a>
                                <a class="btn btn--ghost" href="#/">Về trang chủ</a>
                            </div>
                        </div>
                    </div>`);
                bindEvents();
                return;
            }

            const prepared = currentProducts.map(product => {
                const priceSummary = UI.getProductPriceSummary(product);
                const activeVariants = priceSummary.activeVariants;
                const totalStock = activeVariants.reduce((sum, variant) => sum + Math.max(0, Number(variant.stockQuantity) || 0), 0);
                const parsedSpecs = UI.parseSpecifications(product.specificationsJson);
                const specMap = new Map();

                parsedSpecs.forEach(item => {
                    const normKey = item.key.toLowerCase();
                    if (!specMap.has(normKey)) {
                        specMap.set(normKey, { label: item.key, value: item.value });
                    }
                });

                const imageUrl = UI.getProductMainImage(product);
                const initial = (product.name || '?').trim().charAt(0).toUpperCase();

                return {
                    product,
                    priceSummary,
                    activeVariants,
                    totalStock,
                    specMap,
                    imageUrl,
                    initial
                };
            });

            // Union of all specification keys across compared products (preserving first-seen order).
            const specCatalog = [];
            const seenSpecKeys = new Set();
            prepared.forEach(entry => {
                entry.specMap.forEach((spec, normKey) => {
                    if (!seenSpecKeys.has(normKey)) {
                        seenSpecKeys.add(normKey);
                        specCatalog.push({ normKey, label: spec.label });
                    }
                });
            });

            const basicRows = [
                {
                    label: 'Thương hiệu',
                    values: prepared.map(entry => entry.product.brandName || '—')
                },
                {
                    label: 'Danh mục',
                    values: prepared.map(entry => entry.product.categoryName || '—')
                },
                {
                    label: 'Khoảng giá',
                    values: prepared.map(entry => entry.priceSummary.text)
                },
                {
                    label: 'Phiên bản đang bán',
                    values: prepared.map(entry => {
                        if (entry.activeVariants.length === 0) return 'Chưa có phiên bản mở bán';
                        const summary = entry.activeVariants
                            .slice(0, 3)
                            .map(v => `${v.color} ${v.capacity}`.trim())
                            .filter(Boolean)
                            .join(', ');
                        return entry.activeVariants.length > 3
                            ? `${entry.activeVariants.length} phiên bản (${summary}, ...)`
                            : `${entry.activeVariants.length} phiên bản (${summary})`;
                    })
                },
                {
                    label: 'Tồn kho',
                    values: prepared.map(entry => {
                        if (entry.activeVariants.length === 0) return 'Chưa mở bán';
                        return entry.totalStock > 0 ? `Còn ${entry.totalStock} sản phẩm` : 'Tạm hết hàng';
                    })
                }
            ];

            const basicRowsHtml = basicRows.map(row => `
                <tr>
                    <th>${escapeHtml(row.label)}</th>
                    ${row.values.map(val => `<td>${escapeHtml(val)}</td>`).join('')}
                </tr>`).join('');

            const specRowsHtml = specCatalog.length > 0
                ? specCatalog.map(spec => {
                    const values = prepared.map(entry => {
                        const found = entry.specMap.get(spec.normKey);
                        return found ? found.value : '—';
                    });
                    const distinctNonEmpty = new Set(values.filter(v => v !== '—'));
                    const rowClass = distinctNonEmpty.size > 1 ? ' class="is-diff"' : '';
                    return `
                        <tr${rowClass}>
                            <th>${escapeHtml(spec.label)}</th>
                            ${values.map(val => `<td class="${val === '—' ? 'is-muted' : ''}">${escapeHtml(val)}</td>`).join('')}
                        </tr>`;
                }).join('')
                : `<tr>
                        <th>Thông số kỹ thuật</th>
                        <td colspan="${prepared.length}" class="is-muted">Các sản phẩm đang chọn chưa có thông số kỹ thuật chi tiết.</td>
                   </tr>`;

            UI.render(`
                ${UI.breadcrumb([{ label: 'Trang chủ', href: '#/' }, { label: 'Sản phẩm', href: '#/san-pham' }, { label: 'So sánh sản phẩm', href: '#/so-sanh' }])}
                <div class="container" style="padding-bottom:40px">
                    ${noticesHtml}
                    <div class="compare-header">
                        <div>
                            <h2>So sánh thông số sản phẩm</h2>
                            <p>Đang so sánh <b>${prepared.length}/4</b> sản phẩm</p>
                        </div>
                        <div class="compare-header__actions">
                            <a class="btn btn--outline btn--sm" href="#/san-pham">← Chọn thêm sản phẩm</a>
                            <button class="btn btn--ghost btn--sm" type="button" id="btn-compare-clear-all">Xóa tất cả</button>
                        </div>
                    </div>

                    <div class="panel compare-table-wrap">
                        <table class="compare-table" aria-label="Bảng so sánh sản phẩm">
                            <thead>
                                <tr>
                                    <th>Tiêu chí so sánh</th>
                                    ${prepared.map(entry => `
                                        <th>
                                            <div class="compare-col-head">
                                                <button class="compare-col-head__remove" type="button"
                                                        data-compare-remove-page="${entry.product.id}"
                                                        aria-label="Xóa ${escapeHtml(entry.product.name)} khỏi bảng so sánh"
                                                        title="Xóa khỏi bảng so sánh">×</button>
                                                <a class="compare-col-head__media" href="#/san-pham/${entry.product.id}">
                                                    ${entry.imageUrl
                                                        ? `<img src="${escapeHtml(entry.imageUrl)}" alt="${escapeHtml(entry.product.name)}" onerror="this.hidden=true;this.nextElementSibling.hidden=false;">`
                                                        : ''}
                                                    <span class="compare-col-head__fallback" ${entry.imageUrl ? 'hidden' : ''}>${escapeHtml(entry.initial)}</span>
                                                </a>
                                                <a class="compare-col-head__name" href="#/san-pham/${entry.product.id}">${escapeHtml(entry.product.name)}</a>
                                                <div class="compare-col-head__price">${escapeHtml(entry.priceSummary.text)}</div>
                                            </div>
                                        </th>`).join('')}
                                </tr>
                            </thead>
                            <tbody>
                                <tr class="compare-table__group">
                                    <th colspan="${prepared.length + 1}">Thông tin chung</th>
                                </tr>
                                ${basicRowsHtml}
                                <tr class="compare-table__group">
                                    <th colspan="${prepared.length + 1}">Thông số kỹ thuật</th>
                                </tr>
                                ${specRowsHtml}
                                <tr class="compare-table__actions-row">
                                    <th>Thao tác</th>
                                    ${prepared.map(entry => `
                                        <td>
                                            <div class="compare-cell-actions">
                                                <a class="btn btn--primary btn--sm" href="#/san-pham/${entry.product.id}">Xem chi tiết</a>
                                                <button class="btn btn--ghost btn--sm" type="button" data-compare-remove-page="${entry.product.id}">Xóa</button>
                                            </div>
                                        </td>`).join('')}
                                </tr>
                            </tbody>
                        </table>
                    </div>
                </div>`);

            bindEvents();
        };

        const bindEvents = () => {
            document.querySelectorAll('[data-compare-remove-page]').forEach(button => {
                button.addEventListener('click', () => {
                    const id = Number(button.dataset.compareRemovePage);
                    currentProducts = currentProducts.filter(product => product.id !== id);
                    const nextIds = App.removeCompareId(id, { notify: true, source: 'page' });
                    replaceCompareHash(nextIds);
                    renderHtml();
                });
            });

            const clearAllBtn = document.getElementById('btn-compare-clear-all');
            if (clearAllBtn) {
                clearAllBtn.addEventListener('click', () => {
                    currentProducts = [];
                    App.clearCompareIds({ notify: true, source: 'page' });
                    replaceCompareHash([]);
                    renderHtml();
                });
            }
        };

        renderHtml();
    }

    async function policyPage(params) {
        const key = params.get('id');
        const policy = Mock.policies[key];
        if (!policy) {
            window.location.hash = '#/huong-dan';
            return;
        }
        await Mock.wait();

        UI.render(`
            ${UI.breadcrumb([{ label: 'Trang chủ', href: '#/' }, { label: policy.title, href: `#/chinh-sach/${key}` }])}
            <div class="container" style="padding-bottom:40px">
                <div class="info-page">
                    <h2>${escapeHtml(policy.title)}</h2>
                    <p>${escapeHtml(policy.intro)}</p>
                    ${policy.steps.map(step => `
                        <h3>${escapeHtml(step.title)}</h3>
                        <p>${escapeHtml(step.body)}</p>`).join('')}
                </div>
            </div>`);
    }

    async function orderLookup() {
        UI.loading('Đang tra cứu...');
        await Mock.wait();

        UI.render(`
            ${UI.breadcrumb([{ label: 'Trang chủ', href: '#/' }, { label: 'Tra cứu đơn hàng', href: '#/tra-cuu-don-hang' }])}
            <div class="container" style="padding-bottom:40px">
                <div class="info-page" style="max-width:640px;margin:0 auto">
                    <h2>Tra cứu đơn hàng</h2>
                    <p>Nhập mã đơn hàng (ví dụ <code>20261104ABC123</code>) để xem trạng thái.</p>
                    <form class="form" id="lookup-form" style="margin-top:14px">
                        <label class="field"><span class="field__label">Mã đơn hàng</span><input name="orderNumber" required placeholder="20261104ABC123"></label>
                        <button class="btn btn--primary" type="submit">Tra cứu</button>
                    </form>
                    <p style="margin-top:14px"><a href="#/don-hang">Xem đơn hàng của tôi →</a></p>
                </div>
            </div>`);

        document.getElementById('lookup-form').addEventListener('submit', event => {
            event.preventDefault();
            UI.toast('Chức năng tra cứu bằng mã đơn đang được phát triển.', 'info');
        });
    }

    async function simpleInfoPage(title, intro, extraHtml = '') {
        await Mock.wait();
        UI.render(`
            ${UI.breadcrumb([{ label: 'Trang chủ', href: '#/' }, { label: title, href: '#/' }])}
            <div class="container" style="padding-bottom:40px">
                <div class="info-page">
                    <h2>${escapeHtml(title)}</h2>
                    <p>${escapeHtml(intro)}</p>
                    ${extraHtml}
                </div>
            </div>`);
    }

    async function wishlistPage() {
        UI.loading('Đang tải danh sách yêu thích...');
        const ids = Mock.getWishlist();
        const products = await Promise.all(ids.map(id => Api.catalog.product(id).catch(() => null)));
        const validProducts = products.filter(Boolean);

        UI.render(`
            ${UI.breadcrumb([{ label: 'Trang chủ', href: '#/' }, { label: 'Yêu thích', href: '#/yeu-thich' }])}
            <div class="container" style="padding-bottom:40px">
                <div class="section__head"><h2>Sản phẩm yêu thích</h2><p>${validProducts.length} sản phẩm</p></div>
                ${UI.productGrid(validProducts)}
            </div>`);
    }

    return {
        home,
        productList,
        productDetail,
        cart,
        checkout,
        orders,
        orderDetail,
        account,
        login,
        register,
        comparePage,
        policyPage,
        orderLookup,
        wishlistPage,
        flashSalePage,
        simpleInfoPage,
        addToCart
    };
})();
