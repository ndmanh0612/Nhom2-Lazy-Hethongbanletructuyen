const test = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const source = fs.readFileSync(path.join(__dirname, '../../src/Host/PhoneStore.Api/wwwroot/assets/js/pages.js'), 'utf8');
function setup(hash) {
    const renders = [], pending = [];
    const context = {
        window: { location: { hash } },
        UI: new Proxy({ render: html => renders.push(html), loading() {} }, { get: (target,key) => target[key] || (() => '') }),
        Api: { catalog: { products: () => new Promise(resolve => pending.push(resolve)), categories: async () => [], brands: async () => [] },
            cart: { get: () => new Promise(resolve => pending.push(resolve)) } },
        URLSearchParams
    };
    vm.runInNewContext(source + ';globalThis.pages = Pages;', context);
    return { ...context, renders, pending };
}
test('a delayed homepage cannot replace the page navigated to', async () => {
    const ui = setup('#/');
    const old = ui.pages.home();
    ui.window.location.hash = '#/gio-hang';
    ui.pending[0]({items:[]});
    await old;
    assert.equal(ui.renders.length, 0);
});
test('newer load of the same cart page wins over an earlier request', async () => {
    const ui = setup('#/gio-hang');
    const old = ui.pages.cart();
    const current = ui.pages.cart();
    ui.pending[1]({items:[]}); await current;
    assert.equal(ui.renders.length, 1);
    ui.pending[0]({items:[]}); await old;
    assert.equal(ui.renders.length, 1);
});
