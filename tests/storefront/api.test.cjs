const { test } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const { JSDOM } = require('jsdom');
function setup() {
    const dom = new JSDOM('', { url: 'https://phonestore.test', runScripts: 'outside-only' });
    const w = dom.window;
    w.sessionStorage.setItem('phonestore.accessToken', 'old-token');
    w.localStorage.setItem('phonestore.user', JSON.stringify({ role: 'ADMIN' }));
    w.eval(fs.readFileSync(path.resolve(__dirname, '../../src/Host/PhoneStore.Api/wwwroot/assets/js/api.js'), 'utf8') + '\nwindow.Api = Api;');
    return { dom, w };
}
const response = (status, data) => ({ ok: status < 400, status, text: async () => JSON.stringify({ data }), json: async () => ({ data }) });

test('JSON requests retain Content-Type and payload after refreshing expired token (HTTP 415 regression)', async () => {
    const { w, dom } = setup(); const calls = [];
    w.fetch = async (url, options) => { calls.push({ url, options }); return calls.length === 1 ? response(401) : calls.length === 2 ? response(200, { accessToken: 'new-token' }) : response(201, { id: 42 }); };
    const payload = { name: 'Galaxy S24', variants: [{ sku: 'S24', price: 14999000 }] };
    const result = await w.Api.admin.createProduct(payload);
    assert.equal(result.id, 42); assert.equal(calls.length, 3);
    assert.equal(calls[0].options.headers['Content-Type'], 'application/json');
    assert.equal(calls[2].options.headers['Content-Type'], 'application/json');
    assert.equal(calls[0].options.body, calls[2].options.body);
    assert.equal(calls[2].options.headers.Authorization, 'Bearer new-token');
    assert.equal(typeof payload, 'object'); dom.window.close();
});

test('successful customer login merges the guest cart using the new session', async t => {
    const { w, dom } = setup();
    t.after(() => dom.window.close());
    w.Api.setSession(null, null);
    const requests = [];
    w.fetch = async (url, options) => {
        requests.push({ url, token: options.headers.Authorization });
        return url.endsWith('/auth/login')
            ? response(200, { accessToken: 'customer-token', userId: 1, role: 'CUSTOMER' })
            : response(200, []);
    };

    await w.Api.auth.login('customer@example.com', 'test-password');

    assert.deepEqual(requests, [
        { url: '/api/v1/auth/login', token: undefined },
        { url: '/api/v1/cart/merge-guest', token: 'Bearer customer-token' }
    ]);
});

test('a rejected guest cart merge keeps login and does not replay with a refreshed token', async t => {
    const { w, dom } = setup();
    t.after(() => dom.window.close());
    w.Api.setSession(null, null);
    const requests = [];
    w.fetch = async url => {
        requests.push(url);
        return url.endsWith('/auth/login')
            ? response(200, { accessToken: 'customer-token', userId: 1, role: 'CUSTOMER' })
            : response(401);
    };

    await w.Api.auth.login('customer@example.com', 'test-password');

    assert.deepEqual(requests, ['/api/v1/auth/login', '/api/v1/cart/merge-guest']);
    assert.equal(w.Api.getAccessToken(), 'customer-token');
});

test('image upload preserves FormData and lets the browser set multipart boundary', async () => {
    const { w, dom } = setup(); let options;
    w.fetch = async (_, supplied) => { options = supplied; return response(201, { id: 2 }); };
    await w.Api.admin.uploadProductImage(42, new w.File(['image-data'], 's24.png', { type: 'image/png' }), 0);
    assert.ok(options.body instanceof w.FormData); assert.equal(options.headers['Content-Type'], undefined);
    assert.equal(options.body.get('file').name, 's24.png'); assert.equal(options.body.get('sortOrder'), '0'); dom.window.close();
});

test('a rejected request after token refresh stops retrying', async () => {
    const { w, dom } = setup(); let calls = 0;
    w.fetch = async () => ++calls === 2 ? response(200, { accessToken: 'new-token' }) : response(401);
    await assert.rejects(w.Api.admin.createProduct({ name: 'Test' }), error => error.status === 401);
    assert.equal(calls, 3); dom.window.close();
});
