/* ==========================================================================
   PhoneStore Storefront — App bootstrap & routing
   ========================================================================== */

const App = (() => {
    const COMPARE_STORAGE_KEY = 'phonestore.compareIds';
    const MAX_COMPARE_ITEMS = 4;
    let compareList = loadCompareIds();
    const compareMetaCache = new Map();
    const hydratingCompareIds = new Set();
    // Trang người dùng đang xem trước khi vào đăng nhập/đăng ký → đăng nhập xong quay lại đúng chỗ.
    let returnTo = '#/';
    const AUTH_PATHS = ['/dang-nhap', '/dang-ky', '/quen-mat-khau', '/khoi-phuc-tai-khoan'];

    function normalizeCompareIds(raw) {
        const list = Array.isArray(raw)
            ? raw
            : String(raw || '').split(',').map(part => part.trim()).filter(Boolean);
        const result = [];
        const seen = new Set();
        for (const item of list) {
            const id = Number(item);
            if (!Number.isInteger(id) || id <= 0 || seen.has(id)) continue;
            seen.add(id);
            result.push(id);
            if (result.length >= MAX_COMPARE_ITEMS) break;
        }
        return result;
    }

    function loadCompareIds() {
        try {
            const raw = localStorage.getItem(COMPARE_STORAGE_KEY);
            if (!raw) return [];
            const parsed = JSON.parse(raw);
            return normalizeCompareIds(parsed);
        } catch {
            return [];
        }
    }

    function saveCompareIds(ids) {
        compareList = normalizeCompareIds(ids);
        try {
            localStorage.setItem(COMPARE_STORAGE_KEY, JSON.stringify(compareList));
        } catch {
            // Ignore storage quota/private mode errors gracefully.
        }
        return compareList;
    }

    function cacheCompareProduct(product) {
        if (!product || !product.id) return;
        const id = Number(product.id);
        if (!Number.isInteger(id) || id <= 0) return;

        const existing = compareMetaCache.get(id) || { id, name: '', mainImageUrl: '' };
        const nextName = product.name ? String(product.name).trim() : existing.name;
        const nextImage = UI.getProductMainImage(product) || existing.mainImageUrl;
        compareMetaCache.set(id, { id, name: nextName, mainImageUrl: nextImage });
    }

    /* ---------------- Routing ---------------- */

    function parseHash() {
        const raw = window.location.hash.replace(/^#/, '') || '/';
        const [pathPart, queryPart] = raw.split('?');
        const segments = pathPart.split('/').filter(Boolean);
        const query = new URLSearchParams(queryPart || '');
        return { path: '/' + segments.join('/'), segments, query };
    }

    const routes = [
        { pattern: '/', handler: Pages.home },
        { pattern: '/san-pham', handler: Pages.productList },
        { pattern: '/danh-muc/:id', handler: (params) => {
            const next = new URLSearchParams(params.query);
            next.set('categoryId', params.segments[1]);
            next.set('page', '1');
            window.location.hash = `#/san-pham?${next.toString()}`;
            return Promise.resolve();
        } },
        { pattern: '/san-pham/:id', handler: Pages.productDetail },
        { pattern: '/gio-hang', handler: Pages.cart },
        { pattern: '/thanh-toan', handler: Pages.checkout },
        { pattern: '/don-hang', handler: Pages.orders },
        { pattern: '/don-hang/:id', handler: Pages.orderDetail },
        { pattern: '/tai-khoan', handler: Pages.account },
        { pattern: '/quan-tri/thong-ke', handler: Pages.adminReports },
        { pattern: '/dang-nhap', handler: Pages.login },
        { pattern: '/dang-ky', handler: Pages.register },
        { pattern: '/quen-mat-khau', handler: Pages.forgotPassword },
        { pattern: '/khoi-phuc-tai-khoan', handler: AccountManagement.recovery },
        { pattern: '/xac-minh-so', handler: AccountManagement.phone },
        { pattern: '/quan-ly-khach-hang', handler: AccountManagement.customers },
        { pattern: '/nhat-ky-quan-tri', handler: AccountManagement.audit },
        { pattern: '/flash-sale', handler: Pages.flashSalePage },
        { pattern: '/so-sanh', handler: Pages.comparePage },
        { pattern: '/chinh-sach/:id', handler: Pages.policyPage },
        { pattern: '/tra-cuu-don-hang', handler: Pages.orderLookup },
        { pattern: '/tra-cuu-bao-hanh', handler: Pages.warrantyLookup },
        { pattern: '/yeu-thich', handler: Pages.wishlistPage }
    ];

    let routeRevision = 0;
    async function route() {
        const revision = ++routeRevision;
        const routeHash = window.location.hash;
        const { path, segments, query } = parseHash();
        if (!AUTH_PATHS.includes(path)) {
            returnTo = window.location.hash || '#/';
        }

        // Static informational pages
        const staticPages = {
            '/gioi-thieu': ['Giới thiệu PhoneStore', 'PhoneStore là hệ thống bán lẻ điện thoại và phụ kiện trực tuyến, đồ án Phát Triển Ứng Dụng Phía Máy Chủ Nâng Cao (HP 608819) của Nhóm 2.'],
            '/lien-he': ['Liên hệ', 'Tổng đài 1800 1234 hoạt động 08:00 - 21:30. Email: cskh@phonestore.vn. Trụ sở: 123 Nguyễn Trãi, Quận 1, TP. Hồ Chí Minh.'],
            '/tuy-dung': ['Tuyển dụng', 'Chúng tôi đang cần nhân viên bán hàng, nhân viên kho và kỹ thuật viên. Gửi CV về cskh@phonestore.vn để ứng tuyển.'],
            '/huong-dan': null,
            '/van-chuyen': null,
            '/bao-hanh': null,
            '/doi-tra': null
        };

        if (staticPages[path] === null) {
            await Pages.policyPage({ get: () => path.replace('/', ''), segments, query });
            return;
        }

        if (staticPages[path]) {
            await Pages.simpleInfoPage(staticPages[path][0], staticPages[path][1]);
            return;
        }

        const match = routes
            .map(route => ({ route, params: matchRoute(route.pattern, segments) }))
            .find(entry => entry.params);

        if (!match) {
            UI.render(`
                <div class="container">
                    ${UI.emptyState('🧭', 'Không tìm thấy trang', 'Đường dẫn bạn truy cập không tồn tại.',
                        '<a class="btn btn--primary" href="#/">Về trang chủ</a>')}
                </div>`);
            return;
        }

        try {
            await match.route.handler({
                // Ưu tiên tham số trên đường dẫn (/san-pham/:id), sau đó mới tới query string.
                get: key => (match.params.values && match.params.values[key] !== undefined ? match.params.values[key] : query.get(key)),
                segments: match.params.segments,
                query
            });
        } catch (error) {
            if (revision !== routeRevision || window.location.hash !== routeHash) return;
            console.error(error);
            if (error && error.status === 401) {
                // Phiên hết hạn giữa chừng → đưa về đăng nhập, sau đó quay lại trang này.
                UI.toast('Phiên đăng nhập đã hết hạn, vui lòng đăng nhập lại.', 'error');
                window.location.hash = '#/dang-nhap';
                return;
            }
            UI.errorState(error.message || 'Đã xảy ra lỗi khi tải trang.');
        }
    }

    /** Địa chỉ cần quay lại sau khi đăng nhập/đăng ký (mặc định trang chủ). */
    function afterLoginHash() {
        return returnTo && !AUTH_PATHS.some(path => returnTo.startsWith('#' + path)) ? returnTo : '#/';
    }

    function matchRoute(pattern, segments) {
        const patternSegments = pattern.split('/').filter(Boolean);
        if (patternSegments.length !== segments.length) return null;

        const values = {};
        for (let index = 0; index < patternSegments.length; index += 1) {
            const patternSegment = patternSegments[index];
            if (patternSegment.startsWith(':')) {
                values[patternSegment.slice(1)] = segments[index];
            } else if (patternSegment !== segments[index]) {
                return null;
            }
        }
        return { segments, values };
    }

    /* ---------------- Header / layout ---------------- */

    async function loadCategories() {
        const bar = document.getElementById('category-bar');
        if (!bar) return;
        try {
            const categories = await Api.catalog.categories();
            bar.innerHTML = [
                '<a class="category-link category-link--all" href="#/san-pham">☰ Tất cả sản phẩm</a>',
                ...categories.map(category => `
                    <a class="category-link" href="#/danh-muc/${category.id}">${UI.escapeHtml(category.name)}</a>`),
                '<a class="category-link" href="#/flash-sale">⚡ Flash sale</a>'
            ].join('');
        } catch {
            bar.innerHTML = '<a class="category-link" href="#/san-pham">Tất cả sản phẩm</a>';
        }
    }

    let cartBadgeRevision = 0;

    async function refreshCartBadge() {
        const revision = ++cartBadgeRevision;
        const badge = document.getElementById('cart-count');
        const totalLabel = document.getElementById('cart-total');
        if (!badge || !totalLabel) return;

        try {
            const cart = await Api.cart.get();
            if (revision !== cartBadgeRevision) return;
            badge.textContent = cart.totalQuantity || 0;
            badge.hidden = !cart.totalQuantity;
            totalLabel.textContent = UI.formatCurrency(cart.subtotal || 0);
        } catch {
            if (revision !== cartBadgeRevision) return;
            badge.hidden = true;
            totalLabel.textContent = '0 đ';
        }
    }

    document.addEventListener('phonestore:cart-merge-notice', event => {
        if (event.detail.length) UI.toast(event.detail.join(' '), 'error');
        refreshCartBadge();
    });

    function syncAuthUi() {
        const user = Api.getUser();
        document.querySelectorAll('[data-auth-only]').forEach(node => { node.hidden = !user; });
        document.querySelectorAll('[data-guest-only]').forEach(node => { node.hidden = Boolean(user); });
        document.querySelectorAll('[data-user-name]').forEach(node => { node.textContent = user ? (user.fullName || user.email) : ''; });
        const label = document.getElementById('header-account-label');
        const account = document.getElementById('header-account');
        if (label) label.textContent = user ? 'Tài khoản' : 'Đăng nhập';
        if (account) account.setAttribute('href', user ? '#/tai-khoan' : '#/dang-nhap');
    }

    async function logout() {
        try {
            await Api.auth.logout();
        } catch (error) {
            // Dù server lỗi, phiên phía trình duyệt vẫn đã bị xoá (finally trong Api.auth.logout).
            console.error(error);
        }
        UI.toast('Bạn đã đăng xuất.', 'success');
        if (window.location.hash === '#/' || window.location.hash === '') {
            await route();
        } else {
            window.location.hash = '#/';
        }
    }

    /* ---------------- Quick login ---------------- */

    function openQuickLogin() {
        Pages.addPasswordToggles(document.getElementById('quick-login-form'));
        UI.openModal('quick-login-modal');
    }

    function bindQuickLogin() {
        const modal = document.getElementById('quick-login-modal');
        if (!modal) return;

        Pages.addPasswordToggles(document.getElementById('quick-login-form'));
        modal.querySelectorAll('[data-close-modal]').forEach(node => node.addEventListener('click', () => UI.closeModal('quick-login-modal')));
        const quickLogin = document.getElementById('quick-login-form');
        const validation = UI.bindFormValidation(quickLogin);
        quickLogin.addEventListener('submit', async event => {
            event.preventDefault();
            const form = event.target;
            const button = form.querySelector('[type="submit"]');
            if (button.disabled) return;
            button.disabled = true;
            try {
                await Api.auth.login(form.elements.email.value.trim(), form.elements.password.value);
                UI.closeModal('quick-login-modal');
                UI.toast('Đăng nhập thành công.', 'success');
                form.reset();
                await refreshCartBadge();
                route();
            } catch (error) {
                validation.showApiError(error);
            } finally {
                button.disabled = false;
            }
        });
    }

    /* ---------------- Search ---------------- */

    function bindSearch() {
        const input = document.getElementById('global-search');
        const suggest = document.getElementById('search-suggest');
        if (!input || !suggest) return;

        let timer = null;

        async function renderSuggestions() {
            const keyword = input.value.trim();
            if (keyword.length < 2) {
                suggest.hidden = true;
                suggest.innerHTML = '';
                return;
            }
            try {
                const result = await Api.catalog.products({ search: keyword, page: 1, pageSize: 6 });
                const items = result.items || [];
                if (items.length === 0) {
                    suggest.hidden = true;
                    return;
                }
                suggest.innerHTML = items.map(product => `
                    <a href="#/san-pham/${product.id}">
                        <span>${UI.escapeHtml(product.name)}</span>
                        <small>${UI.formatCurrency(product.minPrice)}</small>
                    </a>`).join('');
                suggest.hidden = false;
            } catch {
                suggest.hidden = true;
            }
        }

        input.addEventListener('input', () => {
            clearTimeout(timer);
            timer = setTimeout(renderSuggestions, 250);
        });

        function search() {
            clearTimeout(timer);
            suggest.hidden = true;
            const keyword = input.value.trim();
            const hash = keyword ? `#/san-pham?search=${encodeURIComponent(keyword)}` : '#/san-pham';
            if (window.location.hash === hash) route();
            else window.location.hash = hash;
        }
        document.querySelector('.search__btn').addEventListener('click', search);
        input.addEventListener('keydown', event => {
            if (event.key === 'Enter') { event.preventDefault(); search(); }
        });

        document.addEventListener('click', event => {
            if (!suggest.contains(event.target) && event.target !== input) {
                suggest.hidden = true;
            }
        });
    }

    /* ---------------- Global events ---------------- */

    function bindGlobalEvents() {
        const scrollTopButton = document.getElementById('btn-scroll-top');
        if (scrollTopButton) {
            scrollTopButton.addEventListener('click', () => {
                window.scrollTo({ top: 0, behavior: 'smooth' });
            });
        }

        // Add-to-cart từ card sản phẩm
        document.addEventListener('click', async event => {
            if (event.target.closest('[data-logout]')) {
                event.preventDefault();
                await logout();
                return;
            }
            const addButton = event.target.closest('[data-add-to-cart]');
            if (addButton) {
                event.preventDefault();
                const productId = Number(addButton.dataset.addToCart);
                let variants = [];
                try {
                    variants = JSON.parse(addButton.dataset.variants || '[]');
                } catch {
                    variants = [];
                }
                if (addButton.disabled) return;
                const originalLabel = addButton.textContent;
                addButton.disabled = true;
                addButton.textContent = 'Đang thêm...';
                try {
                    const product = await Api.catalog.product(productId).catch(() => null);
                    const variant = variants[0] || (product && product.variants && product.variants[0]);
                    await Pages.addToCart(variant, product || { id: productId, name: '' }, 1);
                } finally {
                    addButton.disabled = false;
                    addButton.textContent = originalLabel;
                }
                return;
            }

            const compareButton = event.target.closest('[data-compare]');
            if (compareButton) {
                event.preventDefault();
                const productId = Number(compareButton.dataset.compare);
                compareProducts({
                    id: productId,
                    name: compareButton.dataset.compareName || '',
                    mainImageUrl: compareButton.dataset.compareImage || ''
                });
                return;
            }

            const wishlistButton = event.target.closest('[data-wishlist]');
            if (wishlistButton) {
                event.preventDefault();
                const productId = Number(wishlistButton.dataset.wishlist);
                const list = Mock.toggleWishlist(productId);
                const isActive = list.includes(productId);
                wishlistButton.classList.toggle('is-active', isActive);
                wishlistButton.textContent = isActive ? '♥' : '♡';
                pushWishlist(productId, isActive);
                UI.toast(isActive ? 'Đã thêm vào danh sách yêu thích.' : 'Đã bỏ khỏi danh sách yêu thích.', 'success');
            }
        });

        document.addEventListener('phonestore:auth-changed', () => {
            pullWishlist();
            syncAuthUi();
            refreshCartBadge();
        });

        document.addEventListener('phonestore:rendered', () => {
            syncCompareButtons();
        });
    }

    function isComparing(productId) {
        const id = Number(productId);
        return Number.isInteger(id) && compareList.includes(id);
    }

    function getCompareIds() {
        return [...compareList];
    }

    function syncCompareButtons() {
        document.querySelectorAll('[data-compare]').forEach(button => {
            const id = Number(button.dataset.compare);
            const selected = isComparing(id);
            button.classList.toggle('is-active', selected);
            button.setAttribute('aria-pressed', selected ? 'true' : 'false');
            button.textContent = selected ? 'Đã chọn so sánh' : 'So sánh';
        });

        const detailButton = document.getElementById('btn-compare');
        if (detailButton && detailButton.dataset.compareId) {
            const id = Number(detailButton.dataset.compareId);
            const selected = isComparing(id);
            detailButton.classList.toggle('is-active', selected);
            detailButton.setAttribute('aria-pressed', selected ? 'true' : 'false');
            detailButton.textContent = selected ? '✓ Đã chọn so sánh' : '⇄ So sánh';
        }
    }

    async function hydrateCompareMeta() {
        const missingIds = compareList.filter(id => {
            const meta = compareMetaCache.get(id);
            return (!meta || !meta.name) && !hydratingCompareIds.has(id);
        });
        if (missingIds.length === 0) return;

        missingIds.forEach(id => hydratingCompareIds.add(id));
        let changed = false;
        let staleRemoved = false;

        await Promise.all(missingIds.map(async id => {
            try {
                const product = await Api.catalog.product(id);
                if (product) {
                    cacheCompareProduct(product);
                    changed = true;
                }
            } catch (error) {
                if (error && error.status === 404) {
                    compareList = compareList.filter(itemId => itemId !== id);
                    staleRemoved = true;
                    changed = true;
                }
            } finally {
                hydratingCompareIds.delete(id);
            }
        }));

        if (staleRemoved) {
            saveCompareIds(compareList);
            syncCompareButtons();
        }
        if (changed) {
            renderCompareBar();
        }
    }

    function syncCompareRouteIfActive() {
        if (parseHash().path !== '/so-sanh') return;
        const nextHash = compareList.length ? `#/so-sanh?ids=${compareList.join(',')}` : '#/so-sanh';
        if (window.location.hash === nextHash) {
            route();
        } else {
            window.location.hash = nextHash;
        }
    }

    /** Đẩy thay đổi yêu thích lên server (chỉ khi đã đăng nhập; chưa đăng nhập thì lưu cục bộ). */
    function pushWishlist(productId, isActive) {
        if (!Api.isAuthenticated()) return;
        const call = isActive ? Api.engagement.addWishlist(productId) : Api.engagement.removeWishlist(productId);
        call.catch(() => { /* lỗi mạng: danh sách cục bộ vẫn đúng, lần đăng nhập sau sẽ đồng bộ lại */ });
    }

    /** Sau khi đăng nhập: gộp danh sách cục bộ vào server rồi lấy danh sách chuẩn về. */
    async function pullWishlist() {
        if (!Api.isAuthenticated()) return;
        try {
            const local = Mock.getWishlist();
            await Promise.all(local.map(id => Api.engagement.addWishlist(id).catch(() => null)));
            const serverIds = await Api.engagement.getWishlist();
            Mock.setWishlist(serverIds);
        } catch {
            /* giữ nguyên danh sách cục bộ */
        }
    }

    function compareProducts(product) {
        const productId = Number(typeof product === 'object' && product !== null ? product.id : product);
        if (!Number.isInteger(productId) || productId <= 0) {
            return [...compareList];
        }

        if (typeof product === 'object' && product !== null) {
            cacheCompareProduct(product);
        }

        if (compareList.includes(productId)) {
            return removeCompareId(productId, { notify: true, source: 'toggle' });
        }

        if (compareList.length >= MAX_COMPARE_ITEMS) {
            UI.toast(`Chỉ có thể so sánh tối đa ${MAX_COMPARE_ITEMS} sản phẩm.`, 'error');
            return [...compareList];
        }

        saveCompareIds([...compareList, productId]);
        syncCompareButtons();
        renderCompareBar();
        hydrateCompareMeta();

        if (compareList.length === 1) {
            UI.toast('Đã thêm vào danh sách so sánh. Chọn thêm ít nhất 1 sản phẩm nữa để so sánh.', 'success');
        } else {
            UI.toast('Đã thêm sản phẩm vào danh sách so sánh.', 'success');
        }

        return [...compareList];
    }

    function removeCompareId(productId, options = {}) {
        const id = Number(productId);
        const next = compareList.filter(item => item !== id);
        if (next.length === compareList.length) return [...compareList];

        saveCompareIds(next);
        syncCompareButtons();
        renderCompareBar();

        if (options.notify) {
            UI.toast('Đã bỏ sản phẩm khỏi danh sách so sánh.', 'info');
        }
        if (options.source === 'bar') {
            syncCompareRouteIfActive();
        }
        return [...compareList];
    }

    function clearCompareIds(options = {}) {
        saveCompareIds([]);
        syncCompareButtons();
        renderCompareBar();

        if (options.notify) {
            UI.toast('Đã xóa toàn bộ danh sách so sánh.', 'info');
        }
        if (options.source === 'bar') {
            syncCompareRouteIfActive();
        }
        return [];
    }

    function setCompareIds(ids, products = []) {
        (products || []).forEach(cacheCompareProduct);
        saveCompareIds(ids);
        syncCompareButtons();
        renderCompareBar();
        hydrateCompareMeta();
        return [...compareList];
    }

    function renderCompareBar() {
        const existing = document.getElementById('compare-bar');
        if (existing) existing.remove();

        if (compareList.length === 0) {
            document.body.classList.remove('has-compare-bar');
            return;
        }

        document.body.classList.add('has-compare-bar');
        const canCompare = compareList.length >= 2;
        const itemsHtml = compareList.map(id => {
            const meta = compareMetaCache.get(id) || { id, name: `Sản phẩm #${id}`, mainImageUrl: '' };
            const label = meta.name || `Sản phẩm #${id}`;
            const thumbHtml = meta.mainImageUrl
                ? `<img src="${UI.escapeHtml(meta.mainImageUrl)}" alt="${UI.escapeHtml(label)}">`
                : `<span class="compare-bar__fallback">${UI.escapeHtml(label.charAt(0).toUpperCase() || '#')}</span>`;

            return `
                <div class="compare-bar__item" data-compare-item="${id}">
                    <a class="compare-bar__thumb" href="#/san-pham/${id}" title="${UI.escapeHtml(label)}">${thumbHtml}</a>
                    <a class="compare-bar__name" href="#/san-pham/${id}" title="${UI.escapeHtml(label)}">${UI.escapeHtml(label)}</a>
                    <button class="compare-bar__remove" type="button" data-compare-remove="${id}" aria-label="Bỏ ${UI.escapeHtml(label)} khỏi so sánh">×</button>
                </div>`;
        }).join('');

        const bar = document.createElement('div');
        bar.className = 'compare-bar';
        bar.id = 'compare-bar';
        bar.innerHTML = `
            <div class="compare-bar__summary">
                <span class="compare-bar__count">So sánh <b>${compareList.length}/${MAX_COMPARE_ITEMS}</b></span>
                ${canCompare ? '' : '<span class="compare-bar__hint">Chọn thêm ít nhất 1 sản phẩm nữa để so sánh</span>'}
            </div>
            <div class="compare-bar__items">${itemsHtml}</div>
            <div class="compare-bar__actions">
                ${canCompare
                    ? `<a class="btn btn--primary btn--sm" href="#/so-sanh?ids=${compareList.join(',')}" id="compare-bar-go">So sánh ngay</a>`
                    : '<button class="btn btn--primary btn--sm" type="button" id="compare-bar-go" disabled aria-disabled="true" title="Chọn thêm ít nhất 1 sản phẩm nữa để so sánh">So sánh ngay</button>'}
                <button class="btn btn--ghost btn--sm" type="button" data-compare-clear>Xóa tất cả</button>
            </div>`;
        document.body.appendChild(bar);

        bar.querySelectorAll('[data-compare-remove]').forEach(button => {
            button.addEventListener('click', () => {
                removeCompareId(Number(button.dataset.compareRemove), { notify: true, source: 'bar' });
            });
        });

        bar.querySelector('[data-compare-clear]').addEventListener('click', () => {
            clearCompareIds({ notify: true, source: 'bar' });
        });
    }

    /* ---------------- Init ---------------- */

    async function init() {
        await Api.restoreSession();
        syncAuthUi();
        bindSearch();
        bindQuickLogin();
        bindGlobalEvents();
        loadCategories();
        refreshCartBadge();
        renderCompareBar();
        hydrateCompareMeta();

        window.addEventListener('hashchange', route);
        await route();
    }

    document.addEventListener('DOMContentLoaded', init);

    return {
        init,
        route,
        refreshCartBadge,
        openQuickLogin,
        compareProducts,
        removeCompareId,
        clearCompareIds,
        setCompareIds,
        getCompareIds,
        isComparing,
        syncCompareButtons,
        normalizeCompareIds,
        afterLoginHash,
        logout,
        pushWishlist
    };
})();
