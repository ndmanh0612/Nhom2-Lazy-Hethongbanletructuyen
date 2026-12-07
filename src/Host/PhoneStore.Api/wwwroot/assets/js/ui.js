/* ==========================================================================
   PhoneStore Storefront — UI helpers
   ========================================================================== */

const UI = (() => {
    const app = () => document.getElementById('app');

    /* ---------------- Formatting ---------------- */

    function formatCurrency(value) {
        return new Intl.NumberFormat('vi-VN').format(Math.round(Number(value) || 0)) + ' đ';
    }

    function formatDate(value) {
        if (!value) return '';
        const date = new Date(value);
        if (Number.isNaN(date.getTime())) return '';
        return date.toLocaleString('vi-VN', { day: '2-digit', month: '2-digit', year: 'numeric' });
    }

    function escapeHtml(value) {
        return String(value ?? '')
            .replace(/&/g, '&amp;')
            .replace(/</g, '&lt;')
            .replace(/>/g, '&gt;')
            .replace(/"/g, '&quot;')
            .replace(/'/g, '&#39;');
    }

    /* ---------------- Toast ---------------- */

    function toast(message, type = 'info') {
        const stack = document.getElementById('toast-stack');
        if (!stack) return;
        const node = document.createElement('div');
        node.className = `toast toast--${type}`;
        node.textContent = message;
        stack.appendChild(node);
        setTimeout(() => {
            node.style.opacity = '0';
            node.style.transform = 'translateY(8px)';
            node.style.transition = 'all .2s';
            setTimeout(() => node.remove(), 220);
        }, 3200);
    }

    /* ---------------- Rendering helpers ---------------- */

    function render(html) {
        app().innerHTML = html;
        window.scrollTo({ top: 0, behavior: 'instant' in window ? 'instant' : 'auto' });
        document.dispatchEvent(new CustomEvent('phonestore:rendered'));
    }

    function loading(message = 'Đang tải dữ liệu...') {
        render(`<div class="container"><div class="loading"><div class="spinner"></div><span>${escapeHtml(message)}</span></div></div>`);
    }

    function errorState(message) {
        render(`
            <div class="container">
                <div class="info-page" style="text-align:center">
                    <h2>Rất tiếc, đã có lỗi xảy ra</h2>
                    <p>${escapeHtml(message)}</p>
                    <a class="btn btn--primary" href="#/">Về trang chủ</a>
                </div>
            </div>`);
    }

    function breadcrumb(items) {
        const parts = items.map((item, index) => {
            const isLast = index === items.length - 1;
            return isLast
                ? `<span>${escapeHtml(item.label)}</span>`
                : `<a href="${item.href}">${escapeHtml(item.label)}</a><span>/</span>`;
        });
        return `<nav class="container breadcrumb">${parts.join(' ')}</nav>`;
    }

    function emptyState(icon, title, message, actionHtml = '') {
        return `
            <div class="empty-state">
                <div class="empty-state__icon">${icon}</div>
                <h3>${escapeHtml(title)}</h3>
                <p>${escapeHtml(message)}</p>
                ${actionHtml}
            </div>`;
    }

    function mockBanner(text = 'Tính năng này đang được dựng mockup, chưa có endpoint tương ứng trên backend.') {
        return `<div class="mock-banner"><span>⚠️</span><span><b>Mockup:</b> ${escapeHtml(text)}</span></div>`;
    }

    function statusChip(status) {
        const map = {
            PENDING: 'pending',
            CONFIRMED: 'confirmed',
            SHIPPING: 'shipping',
            DELIVERED: 'delivered',
            CANCELLED: 'cancelled',
            DELIVERY_FAILED: 'failed'
        };
        const labels = {
            PENDING: 'Chờ xác nhận',
            CONFIRMED: 'Đã xác nhận',
            SHIPPING: 'Đang giao',
            DELIVERED: 'Đã giao',
            CANCELLED: 'Đã hủy',
            DELIVERY_FAILED: 'Giao thất bại'
        };
        return `<span class="status-chip status-chip--${map[status] || 'pending'}">${labels[status] || status}</span>`;
    }

    function getProductMainImage(product) {
        if (!product) return '';
        if (product.mainImageUrl) return String(product.mainImageUrl);
        if (!Array.isArray(product.images) || product.images.length === 0) return '';

        const sorted = [...product.images]
            .filter(img => img && img.imageUrl)
            .sort((a, b) => (Number(a.sortOrder ?? 0) - Number(b.sortOrder ?? 0)) || (Number(a.id ?? 0) - Number(b.id ?? 0)));

        return sorted[0] ? String(sorted[0].imageUrl) : '';
    }

    function getProductPriceSummary(product) {
        if (!product) {
            return { minPrice: null, maxPrice: null, hasPrice: false, text: 'Chưa có giá', activeVariants: [] };
        }

        const hasVariantsArray = Array.isArray(product.variants);
        if (hasVariantsArray) {
            const activeVariants = product.variants.filter(variant =>
                variant &&
                variant.isActive === true &&
                variant.price !== null &&
                variant.price !== undefined &&
                variant.price !== '' &&
                Number.isFinite(Number(variant.price))
            );

            if (activeVariants.length === 0) {
                return { minPrice: null, maxPrice: null, hasPrice: false, text: 'Chưa có giá', activeVariants: [] };
            }

            const prices = activeVariants.map(variant => Number(variant.price));
            const minPrice = Math.min(...prices);
            const maxPrice = Math.max(...prices);
            const text = minPrice === maxPrice
                ? formatCurrency(minPrice)
                : `${formatCurrency(minPrice)} – ${formatCurrency(maxPrice)}`;

            return { minPrice, maxPrice, hasPrice: true, text, activeVariants };
        }

        if (product.minPrice !== null && product.minPrice !== undefined && Number.isFinite(Number(product.minPrice))) {
            const minPrice = Number(product.minPrice);
            const maxPrice = product.maxPrice !== null && product.maxPrice !== undefined && Number.isFinite(Number(product.maxPrice))
                ? Number(product.maxPrice)
                : minPrice;
            const text = minPrice === maxPrice
                ? formatCurrency(minPrice)
                : `${formatCurrency(minPrice)} – ${formatCurrency(maxPrice)}`;
            return { minPrice, maxPrice, hasPrice: true, text, activeVariants: [] };
        }

        return { minPrice: null, maxPrice: null, hasPrice: false, text: 'Chưa có giá', activeVariants: [] };
    }

    function formatSpecValue(value) {
        if (value === null || value === undefined) return '—';
        if (typeof value === 'boolean') return value ? 'Có' : 'Không';
        if (typeof value === 'number') return Number.isFinite(value) ? String(value) : '—';
        if (typeof value === 'string') {
            const trimmed = value.trim();
            return trimmed || '—';
        }
        if (Array.isArray(value)) {
            const items = value
                .map(formatSpecValue)
                .filter(item => item && item !== '—');
            return items.length ? items.join(', ') : '—';
        }
        if (typeof value === 'object') {
            const parts = Object.entries(value)
                .map(([k, v]) => {
                    const formatted = formatSpecValue(v);
                    return formatted === '—' ? '' : `${k}: ${formatted}`;
                })
                .filter(Boolean);
            return parts.length ? parts.join(' · ') : '—';
        }
        return '—';
    }

    function parseSpecifications(json) {
        if (!json) return [];
        try {
            const parsed = typeof json === 'string' ? JSON.parse(json) : json;
            if (!parsed || typeof parsed !== 'object') {
                return [];
            }
            if (Array.isArray(parsed)) {
                return parsed
                    .filter(item => item && typeof item === 'object')
                    .map(item => ({
                        key: String(item.key ?? item.name ?? item.label ?? '').trim(),
                        value: formatSpecValue(item.value ?? item.val)
                    }))
                    .filter(item => item.key.length > 0);
            }
            return Object.entries(parsed)
                .map(([key, value]) => ({
                    key: String(key || '').trim(),
                    value: formatSpecValue(value)
                }))
                .filter(item => item.key.length > 0);
        } catch {
            return [];
        }
    }

    function productThumb(product, size = '') {
        const imageUrl = getProductMainImage(product);
        if (imageUrl) {
            return `<img src="${escapeHtml(imageUrl)}" alt="${escapeHtml(product.name)}" ${size}>`;
        }
        const initial = (product && product.name ? product.name : '?').trim().charAt(0).toUpperCase();
        return `<div class="product-card__thumb" ${size}>${escapeHtml(initial)}</div>`;
    }

    function productCard(product) {
        const price = product.minPrice || 0;
        const maxPrice = product.maxPrice || price;
        const hasRange = maxPrice > price;
        const discount = Math.round((1 - price / Math.max(maxPrice, price)) * 100);
        const stock = product.totalStock ?? (product.variants || []).reduce((sum, variant) => sum + (variant.stockQuantity || 0), 0);
        const rating = Mock.ratingFor(product);

        const badges = [];
        if (discount > 0) badges.push(`<span class="badge">-${discount}%</span>`);
        if (product.isNew) badges.push('<span class="badge badge--new">Mới</span>');
        if (stock > 0 && stock < 20) badges.push('<span class="badge badge--hot">Sắp hết</span>');

        const isWishlisted = Mock.getWishlist().includes(product.id);
        const isComparing = Boolean(window.App && typeof window.App.isComparing === 'function' && window.App.isComparing(product.id));
        const mainImageUrl = getProductMainImage(product);

        return `
            <article class="product-card">
                <a class="product-card__media" href="#/san-pham/${product.id}">
                    ${productThumb(product)}
                    ${badges.length ? `<div class="product-card__badges">${badges.join('')}</div>` : ''}
                </a>
                <button class="product-card__wish ${isWishlisted ? 'is-active' : ''}" type="button"
                        data-wishlist="${product.id}" aria-label="Yêu thích sản phẩm">${isWishlisted ? '♥' : '♡'}</button>
                <div class="product-card__body">
                    <a class="product-card__name" href="#/san-pham/${product.id}">${escapeHtml(product.name)}</a>
                    <div class="product-card__meta">${escapeHtml(product.brandName || '')} · ${escapeHtml(product.categoryName || '')}</div>
                    <div class="product-card__rating">
                        <span class="stars">${'★'.repeat(rating.stars)}${'☆'.repeat(5 - rating.stars)}</span>
                        <span>${rating.count} đánh giá</span>
                    </div>
                    <div class="product-card__price">
                        ${formatCurrency(price)}
                        ${hasRange ? `<del>${formatCurrency(maxPrice)}</del>` : ''}
                    </div>
                    <div class="product-card__note">${stock > 0 ? `Còn ${stock} sản phẩm` : 'Tạm hết hàng'}</div>
                    <div class="product-card__actions">
                        <button class="btn btn--primary btn--sm" data-add-to-cart="${product.id}" data-variants='${escapeHtml(JSON.stringify(product.variants || []))}'>Thêm vào giỏ</button>
                        <button class="btn btn--ghost btn--sm ${isComparing ? 'is-active' : ''}" type="button"
                                data-compare="${product.id}"
                                data-compare-name="${escapeHtml(product.name || '')}"
                                data-compare-image="${escapeHtml(mainImageUrl)}"
                                aria-pressed="${isComparing ? 'true' : 'false'}">${isComparing ? 'Đã chọn so sánh' : 'So sánh'}</button>
                    </div>
                </div>
            </article>`;
    }

    function productGrid(products) {
        if (!products || products.length === 0) {
            return emptyState('🔍', 'Không tìm thấy sản phẩm', 'Hãy thử thay đổi bộ lọc hoặc từ khóa tìm kiếm.');
        }
        return `<div class="product-grid">${products.map(productCard).join('')}</div>`;
    }

    /* ---------------- Banner carousel ---------------- */

    function bannerCarousel(banners) {
        const slides = banners.map(banner => `
            <div class="carousel__slide">
                <div class="banner ${banner.theme}">
                    <span class="banner__eyebrow">${escapeHtml(banner.eyebrow)}</span>
                    <h2 class="banner__title">${escapeHtml(banner.title)}</h2>
                    <p class="banner__desc">${escapeHtml(banner.description)}</p>
                    <a class="btn btn--primary" href="${banner.href}" style="align-self:flex-start;padding:11px 22px;font-size:14.5px">${escapeHtml(banner.cta)}</a>
                </div>
            </div>`).join('');

        const dots = banners.map((banner, index) => `
            <button type="button" class="${index === 0 ? 'is-active' : ''}" data-slide="${index}" aria-label="Banner ${index + 1}"></button>`).join('');

        return `
            <div class="carousel" id="banner-carousel">
                <div class="carousel__track" id="banner-track">${slides}</div>
                <div class="carousel__dots">${dots}</div>
                <div class="carousel__arrows">
                    <button type="button" data-slide-prev aria-label="Banner trước">‹</button>
                    <button type="button" data-slide-next aria-label="Banner sau">›</button>
                </div>
            </div>`;
    }

    function bindCarousel(carouselId, intervalMs = 6000) {
        const carousel = document.getElementById(carouselId);
        if (!carousel) return;

        const track = carousel.querySelector('.carousel__track');
        const slides = Array.from(carousel.querySelectorAll('.carousel__slide'));
        const dots = Array.from(carousel.querySelectorAll('[data-slide]'));
        if (slides.length === 0) return;

        let currentIndex = 0;
        let timer = null;

        function goTo(index) {
            currentIndex = (index + slides.length) % slides.length;
            track.style.transform = `translateX(-${currentIndex * 100}%)`;
            dots.forEach((dot, dotIndex) => dot.classList.toggle('is-active', dotIndex === currentIndex));
        }

        function restartTimer() {
            if (timer) clearInterval(timer);
            timer = setInterval(() => goTo(currentIndex + 1), intervalMs);
        }

        dots.forEach(dot => dot.addEventListener('click', () => {
            goTo(Number(dot.dataset.slide));
            restartTimer();
        }));
        carousel.querySelector('[data-slide-next]').addEventListener('click', () => { goTo(currentIndex + 1); restartTimer(); });
        carousel.querySelector('[data-slide-prev]').addEventListener('click', () => { goTo(currentIndex - 1); restartTimer(); });

        goTo(0);
        restartTimer();
    }

    /* ---------------- Countdown flash sale ---------------- */

    function countdownMarkup() {
        return `
            <span class="countdown">
                <span class="countdown__box" data-countdown="hours">00</span>:
                <span class="countdown__box" data-countdown="minutes">00</span>:
                <span class="countdown__box countdown__box--brand" data-countdown="seconds">00</span>
            </span>`;
    }

    function bindCountdown(target, endTime) {
        const nodes = target.querySelectorAll('[data-countdown]');
        if (nodes.length === 0) return;

        function tick() {
            const remaining = Math.max(0, endTime - Date.now());
            const totalSeconds = Math.floor(remaining / 1000);
            const hours = Math.floor(totalSeconds / 3600);
            const minutes = Math.floor((totalSeconds % 3600) / 60);
            const seconds = totalSeconds % 60;
            const values = {
                hours: String(hours).padStart(2, '0'),
                minutes: String(minutes).padStart(2, '0'),
                seconds: String(seconds).padStart(2, '0')
            };
            nodes.forEach(node => { node.textContent = values[node.dataset.countdown]; });
        }

        tick();
        setInterval(tick, 1000);
    }

    /* ---------------- Flash sale card ---------------- */

    function flashCard(item) {
        const soldPercent = Math.min(100, Math.round((item.sold / item.total) * 100));
        return `
            <article class="flash-card">
                <span class="flash-card__badge">${escapeHtml(item.badge)}</span>
                <div class="flash-card__media"><span>${escapeHtml(item.name.charAt(0).toUpperCase())}</span></div>
                <div class="flash-card__body">
                    <div class="flash-card__name">${escapeHtml(item.name)}</div>
                    <div class="flash-card__price">
                        ${formatCurrency(item.price)}
                        <del>${formatCurrency(item.originalPrice)}</del>
                    </div>
                    <div class="flash-card__progress"><span style="width:${soldPercent}%"></span></div>
                    <div class="flash-card__sold">Đã bán ${item.sold}/${item.total}</div>
                </div>
            </article>`;
    }

    function flashSaleSection(options = {}) {
        const sale = Mock.flashSale;
        const endTime = Date.now() + sale.endsAtHours * 3600 * 1000;

        return `
            <section class="flash-sale" id="flash-sale">
                <div class="flash-sale__head">
                    <h3 class="flash-sale__title">⚡ ${escapeHtml(sale.title)}</h3>
                    ${countdownMarkup(endTime)}
                    ${options.showLink !== false ? '<a href="#/khuyen-mai" style="margin-left:auto;color:var(--brand);font-size:13px;font-weight:600">Xem tất cả →</a>' : ''}
                </div>
                <div class="flash-sale__track">
                    ${sale.items.map(flashCard).join('')}
                </div>
            </section>`;
    }

    /* ---------------- Service guarantee strip ---------------- */

    function serviceStrip() {
        return `
            <section class="service-strip">
                ${Mock.serviceGuarantees.map(item => `
                    <div class="service-tile">
                        <span class="service-tile__icon">${item.icon}</span>
                        <span>
                            <b>${escapeHtml(item.title)}</b>
                            <span>${escapeHtml(item.description)}</span>
                        </span>
                    </div>`).join('')}
            </section>`;
    }

    /* ---------------- Brand strip ---------------- */

    function brandStrip() {
        return `
            <section class="brand-strip">
                ${Mock.featuredBrands.map(brand => `
                    <a class="brand-tile" href="#/san-pham?search=${encodeURIComponent(brand.keyword)}">
                        ${escapeHtml(brand.name)}
                        <span>${escapeHtml(brand.keyword)}</span>
                    </a>`).join('')}
            </section>`;
    }

    /* ---------------- Modal ---------------- */

    function openModal(id) {
        const modal = document.getElementById(id);
        if (modal) modal.hidden = false;
    }

    function closeModal(id) {
        const modal = document.getElementById(id);
        if (modal) modal.hidden = true;
    }

    /* ---------------- Address helper ---------------- */

    async function pickAddress(addresses, onPick) {
        if (!addresses || addresses.length === 0) {
            onPick(null);
            return;
        }
        if (addresses.length === 1) {
            onPick(addresses[0]);
            return;
        }

        const modal = document.createElement('div');
        modal.className = 'modal';
        modal.innerHTML = `
            <div class="modal__backdrop" data-close></div>
            <div class="modal__panel" role="dialog" aria-modal="true">
                <button class="modal__close" type="button" data-close aria-label="Đóng">&times;</button>
                <h3 class="modal__title">Chọn địa chỉ nhận hàng</h3>
                <div class="form" style="margin-top:12px">
                    ${addresses.map((address, index) => `
                        <label class="option" style="display:flex;gap:10px;align-items:flex-start;padding:12px">
                            <input type="radio" name="address-choice" value="${index}" ${index === 0 ? 'checked' : ''} style="margin-top:3px">
                            <span>
                                <b>${escapeHtml(address.receiverName)}</b> · ${escapeHtml(address.receiverPhone)}<br>
                                <small style="color:var(--ink-soft)">${escapeHtml(address.addressText)}</small>
                            </span>
                        </label>`).join('')}
                    <button class="btn btn--primary btn--block" type="button" data-confirm>Tiếp tục</button>
                </div>`;

        document.body.appendChild(modal);
        modal.querySelectorAll('[data-close]').forEach(node => node.addEventListener('click', () => modal.remove()));
        modal.querySelector('[data-confirm]').addEventListener('click', () => {
            const selected = modal.querySelector('input[name="address-choice"]:checked');
            modal.remove();
            onPick(addresses[Number(selected.value)]);
        });
    }

    /* ---------------- Prompt ---------------- */

    function prompt(title, label, defaultValue = '') {
        return new Promise(resolve => {
            const modal = document.createElement('div');
            modal.className = 'modal';
            modal.innerHTML = `
                <div class="modal__backdrop" data-close></div>
                <div class="modal__panel modal__panel--sm" role="dialog" aria-modal="true">
                    <button class="modal__close" type="button" data-close aria-label="Đóng">&times;</button>
                    <h3 class="modal__title">${escapeHtml(title)}</h3>
                    <form class="form" style="margin-top:12px">
                        <label class="field">
                            <span class="field__label">${escapeHtml(label)}</span>
                            <textarea name="value" rows="3" required>${escapeHtml(defaultValue)}</textarea>
                        </label>
                        <button class="btn btn--primary btn--block" type="submit">Xác nhận</button>
                    </form>
                </div>`;

            document.body.appendChild(modal);
            const close = () => { modal.remove(); resolve(null); };
            modal.querySelectorAll('[data-close]').forEach(node => node.addEventListener('click', close));
            modal.querySelector('form').addEventListener('submit', event => {
                event.preventDefault();
                const value = modal.querySelector('textarea[name="value"]').value.trim();
                modal.remove();
                resolve(value || null);
            });
        });
    }

    return {
        formatCurrency,
        formatDate,
        escapeHtml,
        toast,
        render,
        loading,
        errorState,
        breadcrumb,
        emptyState,
        mockBanner,
        statusChip,
        getProductMainImage,
        getProductPriceSummary,
        parseSpecifications,
        productThumb,
        productCard,
        productGrid,
        bannerCarousel,
        bindCarousel,
        countdownMarkup,
        bindCountdown,
        flashCard,
        flashSaleSection,
        serviceStrip,
        brandStrip,
        openModal,
        closeModal,
        pickAddress,
        prompt
    };
})();
