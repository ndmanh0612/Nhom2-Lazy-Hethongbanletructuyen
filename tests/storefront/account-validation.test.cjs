const { test } = require('node:test');
const assert = require('node:assert/strict');
const { JSDOM } = require('jsdom');
const fs = require('node:fs');
const path = require('node:path');
const root = path.resolve(__dirname, '../../src/Host/PhoneStore.Api/wwwroot/assets/js');
const read = name => fs.readFileSync(path.join(root, name), 'utf8');
const tick = () => new Promise(resolve => setImmediate(resolve));
test('recovery retains input, maps server fields below inputs and permits corrected resubmit', async () => {
    const dom = new JSDOM('<main id="app"></main>', { url: 'https://store.test/#/quen-mat-khau', runScripts: 'outside-only' });
    try {
        const w = dom.window;
        w.eval(read('ui.js') + '\nwindow.UI = UI;');
        let calls = 0;
        w.Api = { request: async () => {
            if (++calls === 1) throw { message: 'Dữ liệu sai', fieldErrors: { Email: ['Email không hợp lệ.'] } };
            return { challengeId: 'test', message: 'Đã tiếp nhận' };
        }};
        w.eval(read('account-management.js') + '\nwindow.AccountManagement = AccountManagement;');
        w.AccountManagement.recovery();
        for (const form of w.document.forms) for (const input of form.elements)
            if (input.name) Object.defineProperty(form, input.name, { value: input, configurable: true });
        const form = w.document.getElementById('recovery-request');
        form.email.value = 'owner@example.com';
        const submit = () => form.dispatchEvent(new w.Event('submit', { bubbles: true, cancelable: true }));
        submit(); await tick();
        assert.equal(form.email.value, 'owner@example.com');
        assert.equal(form.email.getAttribute('aria-invalid'), 'true');
        const error = w.document.getElementById(form.email.getAttribute('aria-describedby'));
        assert.equal(error.textContent, 'Email không hợp lệ.');
        assert.equal(error.parentElement, form.email.closest('.field'));
        form.email.value = 'fixed@example.com';
        form.email.dispatchEvent(new w.Event('input', { bubbles: true }));
        assert.equal(form.email.hasAttribute('aria-invalid'), false);
        submit(); await tick();
        assert.equal(calls, 2);
        assert.equal(w.document.getElementById('recovery-verify').hidden, false);
        assert.equal(form.querySelector('[type="submit"]').disabled, false);
    } finally { dom.window.close(); }
});
