const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const sourceRoot = path.resolve(__dirname, '../../src/Host/PhoneStore.Api/wwwroot/assets/js');

// Minimal DOM doubles keep these regressions runnable with Node alone.
class Element {
    constructor() { this.events = {}; this.attrs = {}; this.children = []; this.value = ''; this.innerHTML = ''; }
    addEventListener(type, handler) { (this.events[type] ||= []).push(handler); }
    async fire(type, extra = {}) { for (const handler of this.events[type] || []) await handler({ target: this, preventDefault() {}, ...extra }); }
    setAttribute(name, value) { this.attrs[name] = value; }
    appendChild(child) { this.children.push(child); child.parent = this; }
    replaceWith(node) { this.replacement = node; }
    closest() { return this.parent?.className === 'password-wrap' ? this.parent : null; }
    contains() { return false; }
    querySelectorAll() { return []; }
}
function setup() {
    const elements = new Map();
    const element = id => { if (!elements.has(id)) elements.set(id, new Element()); return elements.get(id); };
    const document = { getElementById: element, querySelector: element, addEventListener() {}, createElement: () => new Element() };
    const context = vm.createContext({ document, window: { location: { hash: '' } }, localStorage: { getItem: () => null },
        setTimeout, clearTimeout, URLSearchParams, console,
        Api: { admin: {}, catalog: {}, getUser: () => ({ role: 'ADMIN' }), isStaff: () => true },
        UI: { escapeHtml: value => String(value ?? '').replaceAll('<', '&lt;'), formatCurrency: String, formatDate: String, toast() {}, statusChip: String } });
    vm.runInContext(fs.readFileSync(path.join(sourceRoot, 'pages.js'), 'utf8').replace('        home,', '        loadStocks, loadCodOrders, loadCodCollections, codActionPanel, editAdminProduct,\n        home,') + '\nglobalThis.Pages = Pages;', context);
    vm.runInContext(fs.readFileSync(path.join(sourceRoot, 'app.js'), 'utf8').replace('        init,', '        bindSearch, bindQuickLogin,\n        init,') + '\nglobalThis.App = App;', context);
    return { context, element };
}

test('search button and Enter navigate to the same encoded product query', async () => {
    const { context, element } = setup();
    context.App.bindSearch();
    element('global-search').value = '  Galaxy S24 & 512GB  ';
    await element('.search__btn').fire('click');
    const clicked = context.window.location.hash;
    assert.equal(clicked, '#/san-pham?search=Galaxy%20S24%20%26%20512GB');
    context.window.location.hash = '';
    await element('global-search').fire('keydown', { key: 'Enter' });
    assert.equal(context.window.location.hash, clicked);
    assert.equal(element('search-suggest').hidden, true);
});

test('quick login installs a password toggle that preserves value and resets to hidden', async () => {
    const { context, element } = setup();
    const input = new Element(); input.type = 'password'; input.value = 'Secret123';
    const form = element('quick-login-form');
    form.querySelectorAll = () => input.type === 'password' ? [input] : [];
    context.App.bindQuickLogin();
    const toggle = input.replacement.children[1];
    assert.equal(toggle.type, 'button');
    await toggle.fire('click');
    assert.equal(input.type, 'text'); assert.equal(input.value, 'Secret123');
    assert.equal(toggle.attrs['aria-pressed'], 'true');
    await form.fire('reset');
    assert.equal(input.type, 'password');
    assert.equal(toggle.attrs['aria-pressed'], 'false');
});

test('SKU table uses stockQuantity and resolves SKUs across catalog pages', async () => {
    const { context, element } = setup();
    context.Api.admin.stocks = async () => [{ productVariantId: 447, stockQuantity: 7 }];
    context.Api.admin.variants = async ({ page }) => ({ items: page === 1 ? Array.from({ length: 100 }, (_, id) => ({ id, sku: `SKU-${id}` })) : [{ id: 447, sku: 'GALAXY-S24-BLACK', color: 'Đen', capacity: '512GB' }], hasNextPage: page === 1 });
    await context.Pages.loadStocks();
    const html = element('stock-management').innerHTML;
    assert.match(html, /GALAXY-S24-BLACK/);
    assert.match(html, /<b>7<\/b>/);
    assert.match(html, /data-stock-adjust="447"/);
    assert.doesNotMatch(html, /<b>0<\/b>/);
});

test('COD collections display real amounts and API errors remain visible', async () => {
    const { context, element } = setup();
    context.Api.admin.codCollections = async () => ({ items: [{ orderId: 10, orderNumber: 'ORD-COD', totalAmount: 500000, collectedAmount: 500000, collectedAt: '2026-12-07' }], totalCount: 1, page: 1, totalPages: 1 });
    await context.Pages.loadCodCollections();
    assert.match(element('cod-collections').innerHTML, /ORD-COD/);
    assert.match(element('cod-collections').innerHTML, /500000/);
    context.Api.admin.codCollections = async () => { throw new Error('Forbidden'); };
    await context.Pages.loadCodCollections();
    assert.match(element('cod-collections').innerHTML, /Forbidden/);
    assert.doesNotMatch(element('cod-collections').innerHTML, /Chưa có đơn/);
});

test('COD actions follow pending, confirmed and shipping lifecycle', () => {
    const { context } = setup();
    const panel = status => context.Pages.codActionPanel({ status, totalAmount: 100000 });
    assert.match(panel('PENDING'), /Xác nhận đơn COD/);
    assert.match(panel('CONFIRMED'), /name="trackingNumber"/);
    assert.match(panel('SHIPPING'), /name="collectedAmount"/);
    assert.match(panel('SHIPPING'), /type="checkbox" required/);
    assert.equal(panel('DELIVERED'), '');
    assert.equal(panel('CANCELLED'), '');
});


test('admin product form sends product and initial SKU to the create API', async () => {
    const { context, element } = setup();
    context.Api.catalog.categories = async () => [{ id: 1, name: 'Điện thoại' }];
    context.Api.catalog.brands = async () => [{ id: 2, name: 'Samsung' }];
    const form = element('admin-product-form');
    form.querySelector = () => new Element();
    form.elements = Object.fromEntries(Object.entries({ name: 'Galaxy S24', categoryId: '1', brandId: '2', description: 'Mô tả', specificationsJson: '{}', sku: 'S24-BLK', color: 'Đen', capacity: '512GB', price: '14999000', stockQuantity: '7' }).map(([name, value]) => [name, { value }]));
    form.elements.namedItem = name => form.elements[name];
    let created;
    context.Api.admin.createProduct = async payload => { created = payload; };
    context.Api.admin.stocks = async () => [];
    context.Api.admin.variants = async () => ({ items: [], hasNextPage: false });
    let refreshed = false;
    await context.Pages.editAdminProduct(null, async () => { refreshed = true; });
    assert.match(element('admin-product-editor').innerHTML, /Thêm sản phẩm/);
    await form.fire('submit');
    assert.equal(created.name, 'Galaxy S24');
    assert.equal(created.brandId, 2);
    assert.equal(created.variants[0].price, 14999000);
    assert.equal(created.variants[0].stockQuantity, 7);
    assert.equal(refreshed, true);
});
