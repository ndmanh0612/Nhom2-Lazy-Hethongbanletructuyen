/* ==========================================================================
   PhoneStore Storefront — API client
   - Dùng backend thật cho các chức năng đã hiện thực (Identity, Catalog,
     Cart, Order, Inventory).
   - Các chức năng chưa có endpoint được đánh dấu MOCK và trả dữ liệu giả
     lập từ `mock.js` (khuyến mãi, trả góp, so sánh, đánh giá, yêu thích...).
   ========================================================================== */

const Api = (() => {
    const BASE = '/api/v1';
    const ACCESS_TOKEN_KEY = 'phonestore.accessToken';
    const USER_KEY = 'phonestore.user';

    let accessToken = sessionStorage.getItem(ACCESS_TOKEN_KEY) || null;
    let sessionRevision = 0;
    let refreshPromise = null;

    /* ---------------- Token / user state ---------------- */

    function getAccessToken() {
        return accessToken;
    }

    function setSession(token, user) {
        sessionRevision += 1;
        writeSession(token, user);
    }

    function writeSession(token, user) {
        accessToken = token || null;
        if (token) {
            sessionStorage.setItem(ACCESS_TOKEN_KEY, token);
        } else {
            sessionStorage.removeItem(ACCESS_TOKEN_KEY);
        }
        if (user) {
            localStorage.setItem(USER_KEY, JSON.stringify(user));
        } else {
            localStorage.removeItem(USER_KEY);
        }
        document.dispatchEvent(new CustomEvent('phonestore:auth-changed'));
    }

    function getUser() {
        try {
            return JSON.parse(localStorage.getItem(USER_KEY) || 'null');
        } catch {
            return null;
        }
    }

    function isAuthenticated() {
        return Boolean(accessToken);
    }

    function isStaff() {
        const user = getUser();
        return Boolean(user && (user.role === 'STAFF' || user.role === 'ADMIN'));
    }

    /* ---------------- HTTP core ---------------- */

    function readCsrfToken() {
        const match = document.cookie.split('; ').find(row => row.startsWith('phonestore_csrf='));
        return match ? decodeURIComponent(match.split('=')[1]) : null;
    }

    async function request(path, options = {}, mayRetry = true) {
        const method = (options.method || 'GET').toUpperCase();
        const headers = Object.assign({ 'Accept': 'application/json' }, options.headers || {});
        const requestToken = accessToken;
        const requestRevision = sessionRevision;
        const multipart = typeof FormData !== 'undefined' && options.body instanceof FormData;
        let body = options.body;
        if (body !== undefined && !multipart) {
            headers['Content-Type'] = 'application/json';
            if (typeof body !== 'string') body = JSON.stringify(body);
        }
        if (requestToken) headers['Authorization'] = `Bearer ${requestToken}`;
        if (!['GET', 'HEAD', 'OPTIONS'].includes(method)) {
            const csrfToken = readCsrfToken();
            if (csrfToken) headers['X-CSRF-TOKEN'] = csrfToken;
        }
        const response = await fetch(`${BASE}${path}`, { ...options, body, method, headers });
        const text = await response.text();
        const payload = text ? safeParse(text) : null;

        // Credentials errors must retain the backend error. Protected requests retry once.
        const preserveUnauthorized = path.startsWith('/auth/') || path === '/cart/merge-guest';
        if (response.status === 401 && !preserveUnauthorized && requestRevision === sessionRevision) {
            if (mayRetry && requestToken) {
                const renewed = accessToken && accessToken !== requestToken
                    ? true : await tryRefreshToken();
                if (renewed && requestRevision === sessionRevision) return request(path, options, false);
            }
            if (requestRevision === sessionRevision && accessToken === requestToken) setSession(null, null);
        }
        if (!response.ok) {
            throw new ApiError(payload?.message || `Yêu cầu thất bại (HTTP ${response.status}).`,
                payload?.code || 'HTTP_ERROR', response.status, payload?.fieldErrors);
        }
        return payload?.data !== undefined ? payload.data : payload;
    }

    function safeParse(text) {
        try {
            return JSON.parse(text);
        } catch {
            return null;
        }
    }

    async function tryRefreshToken() {
        if (refreshPromise) return refreshPromise;
        const revision = sessionRevision;
        refreshPromise = (async () => {
            try {
                const csrfToken = readCsrfToken();
                const response = await fetch(`${BASE}/auth/refresh`, {
                    method: 'POST',
                    headers: csrfToken ? { 'X-CSRF-TOKEN': csrfToken } : {}
                });
                if (!response.ok) return false;
                const payload = await response.json();
                const data = payload?.data;
                // A logout or another login while refreshing must win.
                if (!data?.accessToken || revision !== sessionRevision) return false;
                const user = data.userId == null ? getUser() : {
                    id: data.userId, email: data.email, fullName: data.fullName, role: data.role
                };
                writeSession(data.accessToken, user);
                return true;
            } catch {
                return false;
            }
        })();
        try { return await refreshPromise; }
        finally { refreshPromise = null; }
    }

    /**
     * Khôi phục phiên khi mở lại tab/trình duyệt: access token nằm trong sessionStorage nên bị mất,
     * nhưng refresh token (cookie HttpOnly) còn hạn → đổi lấy access token mới thay vì bắt đăng nhập lại.
     */
    async function restoreSession() {
        if (accessToken || !getUser()) return Boolean(accessToken);
        const revision = sessionRevision;
        const ok = await tryRefreshToken();
        if (!ok && revision === sessionRevision) setSession(null, null);
        return ok;
    }

    class ApiError extends Error {
        constructor(message, code, status, fieldErrors) {
            super(message);
            this.name = 'ApiError';
            this.code = code;
            this.status = status;
            this.fieldErrors = fieldErrors || null;
        }
    }

    let pendingGuestCart = Promise.resolve();

    function guestCartRequest(operation) {
        const result = pendingGuestCart.then(operation);
        pendingGuestCart = result.catch(() => {});
        return result;
    }

    async function mergeGuestCart(user) {
        if (user.role !== 'CUSTOMER') return;
        const revision = sessionRevision;
        await pendingGuestCart;
        if (revision !== sessionRevision) return;

        try {
            const notices = await request('/cart/merge-guest', { method: 'POST' });
            if (revision === sessionRevision)
                document.dispatchEvent(new CustomEvent('phonestore:cart-merge-notice', { detail: Array.isArray(notices) ? notices : [] }));
        } catch (error) {
            if (revision !== sessionRevision) return;
            document.dispatchEvent(new CustomEvent('phonestore:cart-merge-notice', {
                detail: ['Giỏ khách chưa được nhập vào tài khoản. ' + error.message]
            }));
        }
    }

    /* ---------------- Identity (FR-01 → FR-03) ---------------- */

    const auth = {
        async login(email, password) {
            const data = await request('/auth/login', { method: 'POST', body: { email, password } });
            setSession(data.accessToken, { id: data.userId, email: data.email, fullName: data.fullName, role: data.role });
            await mergeGuestCart(data);
            return data;
        },

        async register(payload) {
            const data = await request('/auth/register', { method: 'POST', body: payload });
            setSession(data.accessToken, { id: data.userId, email: data.email, fullName: data.fullName, role: data.role });
            await mergeGuestCart(data);
            return data;
        },

        async forgotPassword(email) {
            return request('/auth/forgot-password', { method: 'POST', body: { email } });
        },

        async resetPassword(email, code, newPassword) {
            return request('/auth/reset-password', { method: 'POST', body: { email, code, newPassword } });
        },

        async logout() {
            try {
                await request('/auth/logout', { method: 'POST' });
            } finally {
                setSession(null, null);
            }
        },

        async profile() {
            return request('/me');
        },

        async updateProfile(payload) {
            const profile = await request('/me', { method: 'PATCH', body: payload });
            setSession(accessToken, { ...getUser(), ...profile });
            return profile;
        },

        async changePassword(currentPassword, newPassword) {
            const result = await request('/me/change-password', { method: 'POST', body: { currentPassword, newPassword } });
            setSession(null, null);
            return result;
        },

        async addresses() {
            return request('/me/addresses');
        },

        async updateAddress(id, payload) {
            return request(`/me/addresses/${id}`, { method: 'PUT', body: payload });
        },

        async deleteAddress(id) {
            return request(`/me/addresses/${id}`, { method: 'DELETE' });
        },

        async addAddress(payload) {
            return request('/me/addresses', { method: 'POST', body: payload });
        }
    };

    /* ---------------- Catalog (FR-04, FR-05, FR-12) ---------------- */

    const catalog = {
        async products(query = {}) {
            const params = new URLSearchParams();
            Object.entries(query).forEach(([key, value]) => {
                if (value !== null && value !== undefined && value !== '') {
                    params.set(key, value);
                }
            });
            const suffix = params.toString() ? `?${params.toString()}` : '';
            return request(`/products${suffix}`);
        },

        async product(id) {
            return request(`/products/${id}`);
        },

        async categories() {
            return request('/categories');
        },

        async brands() {
            return request('/brands');
        }
    };

    /* ---------------- Cart (FR-06) ---------------- */

    function cartMutation(path, options) {
        if (isAuthenticated()) return request('/cart' + path, options);
        return guestCartRequest(async () => {
            await request('/cart/guest');
            return request('/cart/guest' + path, options);
        });
    }

    const cart = {
        async get() {
            return isAuthenticated() ? request('/cart') : guestCartRequest(() => request('/cart/guest'));
        },

        async addItem(productVariantId, quantity = 1) {
            return cartMutation('/items', { method: 'POST', body: { productVariantId, quantity } });
        },

        async updateItem(cartItemId, quantity) {
            return cartMutation(`/items/${cartItemId}`, { method: 'PUT', body: { quantity } });
        },

        async removeItem(cartItemId) {
            return cartMutation(`/items/${cartItemId}`, { method: 'DELETE' });
        }
    };

    /* ---------------- Order (FR-07 → FR-11) ---------------- */

    const order = {
        async list(query = {}) {
            const params = new URLSearchParams();
            Object.entries(query).forEach(([key, value]) => {
                if (value !== null && value !== undefined && value !== '') {
                    params.set(key, value);
                }
            });
            const suffix = params.toString() ? `?${params.toString()}` : '';
            return request(`/orders${suffix}`);
        },

        async detail(orderId) {
            return request(`/orders/${orderId}`);
        },

        async checkout(payload) {
            return request('/orders/checkout', { method: 'POST', body: payload });
        },

        async previewCoupon(code, subtotal) {
            return request('/orders/coupons/preview', { method: 'POST', body: { code, subtotal } });
        },

        async paymentOptions() { return request('/orders/payment-options'); },
        async payment(orderId) { return request(`/orders/${orderId}/payment`); },
        async sepayCheckout(orderId) { return request(`/orders/${orderId}/payment/checkout`, { method: 'POST' }); },

        async cancel(orderId, reason) {
            return request(`/orders/${orderId}/cancel`, { method: 'POST', body: { reason } });
        }
    };

    /* ---------------- Inventory & staff (FR-10, FR-11, FR-14, FR-15) ---------------- */

    const admin = {
        async dashboard(query = {}) { return request(`/admin/reports/dashboard?${new URLSearchParams(query)}`); },
        async coupons() { return request('/admin/coupons'); },
        async createCoupon(payload) { return request('/admin/coupons', { method: 'POST', body: payload }); },
        async toggleCoupon(id) { return request(`/admin/coupons/${id}/toggle`, { method: 'PATCH' }); },
        async auditLogs(query = {}) { return request(`/admin/audit-logs?${new URLSearchParams(query)}`); },
        async createVariant(id, payload) { return request(`/admin/products/${id}/variants`, { method: 'POST', body: payload }); },
        async addProductImage(id, imageUrl, sortOrder) { return request(`/admin/products/${id}/images`, { method: 'POST', body: { imageUrl, sortOrder } }); },
        async uploadProductImage(id, file, sortOrder) {
            const body = new FormData(); body.append('file', file); body.append('sortOrder', String(sortOrder));
            return request(`/admin/products/${id}/images/upload`, { method: 'POST', body });
        },
        async deleteProductImage(id) { return request(`/admin/products/images/${id}`, { method: 'DELETE' }); },
        async importStock(payload) { return request('/admin/inventory/stocks/import', { method: 'POST', body: payload }); },
        async products(query = {}) { return request(`/admin/products?${new URLSearchParams(query)}`); },
        async product(id) { return request(`/admin/products/${id}`); },
        async createProduct(payload) { return request('/admin/products', { method: 'POST', body: payload }); },
        async updateProduct(id, payload) { return request(`/admin/products/${id}`, { method: 'PUT', body: payload }); },
        async deleteProduct(id) { return request(`/admin/products/${id}`, { method: 'DELETE' }); },
        async variants(query = {}) { return request(`/admin/products/variants?${new URLSearchParams(query)}`); },
        async updateVariant(id, payload) { return request(`/admin/products/variants/${id}`, { method: 'PUT', body: payload }); },
        async adjustStock(payload) { return request('/admin/inventory/stocks/adjust', { method: 'POST', body: payload }); },
        async codOrders(query = {}) { return request(`/admin/orders/cod-orders?${new URLSearchParams(query)}`); },
        async qrPayments(query = {}) {
            return request(`/admin/orders/qr-payments?${new URLSearchParams(query)}`);
        },
        async confirmPayment(orderId, payload) {
            return request(`/orders/${orderId}/payment/confirm`, { method: 'POST', body: payload });
        },
        async confirmRefund(orderId, payload) {
            return request(`/orders/${orderId}/payment/refund`, { method: 'POST', body: payload });
        },
        async stocks() {
            return request('/admin/inventory/stocks');
        },

        async lowStock(threshold = 10) {
            return request(`/admin/inventory/low-stock?threshold=${threshold}`);
        },

        async movements(query = {}) {
            const params = new URLSearchParams(query);
            return request(`/admin/inventory/movements?${params.toString()}`);
        },

        async codCollections(query = {}) {
            const params = new URLSearchParams(query);
            return request(`/admin/orders/cod-collections?${params.toString()}`);
        },

        async staff(query = {}) {
            const params = new URLSearchParams(query);
            return request(`/admin/staff?${params.toString()}`);
        },

        async createStaff(payload) {
            return request('/admin/staff', { method: 'POST', body: payload });
        },

        async changeRole(id, role) {
            return request(`/admin/staff/${id}/role`, { method: 'PATCH', body: { role } });
        },

        async lockAccount(id, isLocked, reason) {
            return request(`/admin/staff/${id}/lock`, { method: 'PATCH', body: { isLocked, reason } });
        },

        async resetPassword(id, newPassword) {
            return request(`/admin/staff/${id}/reset-password`, { method: 'POST', body: { newPassword } });
        },

        async dashboard(query = {}) {
            return request(`/admin/reports/dashboard?${new URLSearchParams(query)}`);
        },

        async confirmOrder(orderId, note) {
            return request(`/orders/${orderId}/confirm`, { method: 'POST', body: { note } });
        },

        async shipOrder(orderId, payload) {
            return request(`/orders/${orderId}/ship`, { method: 'POST', body: payload });
        },

        async deliverOrder(orderId, collectedAmount, note) {
            return request(`/orders/${orderId}/deliver`, { method: 'POST', body: { collectedAmount, note } });
        }
    };

    /* ---------------- Đánh giá & yêu thích ---------------- */

    const engagement = {
        getReviews(productId) {
            return request(`/products/${productId}/reviews`);
        },
        saveReview(productId, rating, comment) {
            const user = getUser();
            return request(`/products/${productId}/reviews`, {
                method: 'PUT',
                body: { reviewerName: user ? user.fullName : null, rating, comment }
            });
        },
        deleteReview(productId) {
            return request(`/products/${productId}/reviews`, { method: 'DELETE' });
        },
        getWishlist() {
            return request('/me/wishlist');
        },
        addWishlist(productId) {
            return request(`/me/wishlist/${productId}`, { method: 'PUT' });
        },
        removeWishlist(productId) {
            return request(`/me/wishlist/${productId}`, { method: 'DELETE' });
        }
    };

    /* ---------------- Flash sale ---------------- */

    const flashSale = {
        get(slot) {
            return request(slot === null || slot === undefined ? '/flash-sales' : `/flash-sales?slot=${slot}`);
        },
        setReminder(itemId, enabled) {
            return request(`/flash-sales/items/${itemId}/reminder`, { method: enabled ? 'PUT' : 'DELETE' });
        }
    };

    return { auth, catalog, cart, order, admin, engagement, flashSale, ApiError, getAccessToken, getUser, setSession, restoreSession, isAuthenticated, isStaff, request };
})();
