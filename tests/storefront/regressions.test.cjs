const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { JSDOM } = require('jsdom');
const root = path.resolve(__dirname, '../../src/Host/PhoneStore.Api/wwwroot');
const read = file => fs.readFileSync(path.join(root, file), 'utf8');
const page = items => ({ items, page: 1, totalCount: items.length, totalPages: 1 });
const tick = () => new Promise(resolve => setImmediate(resolve));
async function until(predicate) { for (let n = 0; n < 100; n++) { if (predicate()) return; await tick(); } assert.ok(predicate(), 'Async UI operation did not complete'); }
function setup() {
    const dom = new JSDOM(read('index.html'), { url: 'https://phonestore.test/', runScripts: 'outside-only' });
    const w = dom.window;
    const messages = [];
    w.UI = { escapeHtml: value => String(value ?? '').replaceAll('&', '&amp;').replaceAll('<', '&lt;').replaceAll('"', '&quot;'),
        formatCurrency: value => String(value), formatDate: String, toast: message => messages.push(message), statusChip: String,
        render: html => { w.document.getElementById('app').innerHTML = html; }, loading() {}, breadcrumb: () => '',
        openModal: id => { w.document.getElementById(id).hidden = false; }, closeModal: id => { w.document.getElementById(id).hidden = true; } };
    w.eval(read('assets/js/ui.js') + '\nwindow.UI.bindFormValidation = UI.bindFormValidation;');
    w.Api = { admin: {}, catalog: {}, cart: {}, auth: {}, order: {}, getUser: () => ({ role: 'ADMIN' }), isStaff: () => true, isAuthenticated: () => true };
    w.eval(read('assets/js/pages.js').replace('        home,', '        loadStocks, loadStaffDashboard, loadCodCollections, editAdminProduct, selectedCartItems, saveCartSelection, cartTotals,\n        home,') + '\nwindow.Pages = Pages;');
    const appSource = read('assets/js/app.js').replace("    document.addEventListener('DOMContentLoaded', init);", '').replace('        init,', '        bindSearch, bindQuickLogin,\n        init,');
    w.eval(read('assets/js/account-management.js') + '\nwindow.AccountManagement = AccountManagement;');
    w.eval(appSource + '\nwindow.App = App;');
    const node = selector => w.document.querySelector(selector);
    const change = input => input.dispatchEvent(new w.Event('change', { bubbles: true }));
    const submit = form => form.dispatchEvent(new w.Event('submit', { bubbles: true, cancelable: true }));
    return { w, dom, node, change, submit, messages };
}

test('search button and Enter both navigate with encoded search text', () => {
    const { w, node, dom } = setup();
    w.App.bindSearch(); node('#global-search').value = ' Galaxy S24 & 512GB ';
    node('.search__btn').click(); const clicked = w.location.hash;
    assert.equal(clicked, '#/san-pham?search=Galaxy%20S24%20%26%20512GB');
    w.location.hash = ''; node('#global-search').dispatchEvent(new w.KeyboardEvent('keydown', { key: 'Enter' }));
    assert.equal(w.location.hash, clicked); dom.window.close();
});

test('quick login serializes submissions and enables retry after failure', async () => {
    const { w, node, submit, dom } = setup();
    try {
        let calls = 0, reject;
        w.Api.auth.login = () => { calls++; return new Promise((_, fail) => { reject = fail; }); };
        w.App.bindQuickLogin();
        const form = node('#quick-login-form');
        form.elements.email.value = 'owner@example.com'; form.elements.password.value = 'Password123';
        submit(form); submit(form);
        assert.equal(calls, 1);
        assert.equal(form.querySelector('[type="submit"]').disabled, true);
        reject(new Error('Try again')); await tick();
        assert.equal(form.querySelector('[type="submit"]').disabled, false);
        assert.equal(form.elements.email.value, 'owner@example.com');
        submit(form); assert.equal(calls, 2);
        reject(new Error('Try again')); await tick();
    } finally { dom.window.close(); }
});

test('quick login popup has a working password toggle and hides again on reset', () => {
    const { w, node, dom } = setup(); w.App.bindQuickLogin(); w.App.openQuickLogin();
    const input = node('#quick-login-form [name="password"]'); input.value = 'Secret123';
    const toggle = node('#quick-login-form .password-toggle'); assert.ok(toggle);
    toggle.click(); assert.equal(input.type, 'text'); assert.equal(input.value, 'Secret123');
    assert.equal(toggle.getAttribute('aria-pressed'), 'true');
    node('#quick-login-form').reset(); assert.equal(input.type, 'password');
    assert.equal(node('#quick-login-form').querySelectorAll('.password-toggle').length, 1); dom.window.close();
});

test('inventory has separate positive import/export fields and staff cannot load inventory', async () => {
    const { w, node, submit, dom } = setup();
    node('#app').innerHTML = '<div id="stock-management"></div>';
    w.Api.admin.stocks = async () => [{ productVariantId: 447, stockQuantity: 7 }];
    w.Api.admin.variants = async () => page([{ id: 447, sku: 'S24-BLACK', color: 'Đen', capacity: '512GB' }]);
    await w.Pages.loadStocks(); assert.match(node('#stock-management').textContent, /S24-BLACK/);
    assert.equal(node('[name="importQuantity"]').min, '1'); assert.equal(node('[name="exportQuantity"]').min, '1');
    let imported, exported;
    w.Api.admin.importStock = async payload => { imported = payload; };
    w.Api.admin.adjustStock = async payload => { exported = payload; };
    node('[name="importQuantity"]').value = '2'; node('[name="note"]').value = 'Nhập thêm'; submit(node('[data-stock-adjust]'));
    await until(() => imported); assert.equal(imported.quantity, 2); await tick();
    node('[name="exportQuantity"]').value = '3'; node('[name="note"]').value = 'Xuất kho'; submit(node('[data-stock-adjust]'));
    await until(() => exported); assert.equal(exported.delta, -3);
    let calls = 0; w.Api.getUser = () => ({ role: 'STAFF' }); w.Api.admin.stocks = async () => { calls++; return []; };
    await w.Pages.loadStocks(); assert.equal(calls, 0); dom.window.close();
});

test('cart selection updates totals, survives reload and checkout sends only selected IDs', async () => {
    const { w, node, change, submit, dom } = setup();
    const data = { id: 7, userId: 9, subtotal: 12000000, totalQuantity: 2, items: [
        { id: 11, productName: 'Phone', sku: 'PHONE', unitPrice: 9000000, subtotal: 9000000, quantity: 1 },
        { id: 12, productName: 'Watch', sku: 'WATCH', unitPrice: 3000000, subtotal: 3000000, quantity: 1 }] };
    w.Api.cart.get = async () => data;
    await w.Pages.cart(); node('[data-select-cart="12"]').checked = false; change(node('[data-select-cart="12"]'));
    await until(() => node('#cart-checkout')?.textContent.includes('(1 sản phẩm)'));
    assert.match(node('.summary-row--total').textContent, /9030000/);
    w.Api.auth.addresses = async () => [
        { receiverName: 'Nguyễn Văn A', receiverPhone: '0912345678', addressText: 'Hà Nội' },
        { receiverName: 'Nguyễn Văn B', receiverPhone: '0987654321', addressText: 'Hải Phòng' }
    ];
    w.Api.auth.profile = async () => ({ fullName: 'Nguyễn Văn A', phone: '0912345678' });
    w.Api.order.paymentOptions = async () => ({ qrEnabled: true });
    await w.Pages.checkout();
    assert.equal(node('#app').textContent.includes('WATCH'), false);
    const form = node('#checkout-form');
    assert.equal(form.elements.receiverName.value, 'Nguyễn Văn A');

    w.Api.order.checkout = async () => {
        throw Object.assign(new Error('Dữ liệu không hợp lệ.'), { fieldErrors: { ReceiverPhone: ['Số điện thoại không hợp lệ.'] } });
    };
    submit(form);
    await until(() => form.elements.receiverPhone.getAttribute('aria-invalid') === 'true');

    form.elements.addressChoice.value = '1';
    change(form.elements.addressChoice);
    assert.equal(form.elements.receiverPhone.getAttribute('aria-invalid'), null);

    let payload;
    w.Api.order.checkout = async data => { payload = data; return { id: 99 }; };
    submit(form);
    await until(() => payload);
    assert.deepEqual(Array.from(payload.cartItemIds), [11]);
    assert.equal(payload.receiverName, 'Nguyễn Văn B');
    assert.equal(payload.shippingAddress, 'Hải Phòng');
    dom.window.close();
});

async function productEditor(env) {
    const { w, node } = env; node('#app').innerHTML = '<div id="admin-product-editor"></div>';
    w.Api.catalog.categories = async () => [{ id: 1, name: 'Điện thoại' }];
    w.Api.catalog.brands = async () => [{ id: 2, name: 'Samsung' }];
    await w.Pages.editAdminProduct(null, async () => {});
    const form = node('#admin-product-form');
    for (const [name, value] of Object.entries({ name: 'Galaxy S24', description: 'Mô tả', imageUrls: 'https://images.test/s24.png' })) form.elements[name].value = value;
    const row = node('#new-product-variants fieldset');
    for (const [name, value] of Object.entries({ sku: 'S24-BLACK', color: 'Đen', capacity: '512GB', price: '14999000', stockQuantity: '7' })) row.querySelector(`[name="${name}"]`).value = value;
    return form;
}

test('complete product creates a hidden draft, adds media, then publishes; upload retry does not duplicate product', async () => {
    const env = setup(); const { w, node, submit, dom } = env;
    const form = await productEditor(env);
    let creates = 0, imageAttempts = 0, published;
    w.Api.admin.createProduct = async payload => { creates++; assert.equal(payload.isActive, false); assert.equal(payload.variants[0].stockQuantity, 7); return { id: 42 }; };
    w.Api.admin.addProductImage = async () => { imageAttempts++; if (imageAttempts === 1) throw new Error('Storage offline'); };
    w.Api.admin.updateProduct = async (id, payload) => { published = { id, payload }; };
    submit(form); await until(() => !node('#admin-product-error').hidden);
    assert.match(node('#admin-product-error').textContent, /lưu nháp/); assert.equal(creates, 1);
    submit(form); await until(() => published); assert.equal(creates, 1); assert.equal(imageAttempts, 2); assert.equal(published.payload.isActive, true);
    assert.equal(published.id, 42); dom.window.close();
});

test('admin reports show revenue and store activities; staff are redirected', async () => {
    const { w, node, dom } = setup();
    w.Api.admin.dashboard = async () => ({ revenue: { totalRevenue: 9000000, totalShippingFee: 30000, deliveredOrderCount: 1 }, totalOrders: 3, orderCountsByStatus: { PENDING: 2, DELIVERED: 1 }, lowStockItems: [] });
    w.Api.admin.auditLogs = async () => page([{ id: '1', action: 'CodCollected', occurredAt: '2026-12-07', entityType: 'orders', entityId: '99', actorId: 2 }]);
    await w.Pages.adminReports(); assert.match(node('#report-summary').textContent, /9000000/); assert.match(node('#report-activity').textContent, /Thu tiền COD/);
    w.Api.getUser = () => ({ role: 'STAFF' }); await w.Pages.adminReports(); assert.equal(w.location.hash, '#/tai-khoan'); dom.window.close();
});
