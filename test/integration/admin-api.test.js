// test/integration/admin-api.test.js
// Admin HTTP API: login, forced password change, protected reports, brute-force lockout.
'use strict';
const { test, before, after } = require('node:test');
const assert = require('node:assert/strict');
const { startServer } = require('../helpers/server');

let srv;
before(async () => { srv = await startServer(); });
after(async () => { await srv?.stop(); });

const post = (p, body, token) => fetch(srv.url + p, { method: 'POST', headers: { 'Content-Type': 'application/json', ...(token && { Authorization: `Bearer ${token}` }) }, body: JSON.stringify(body) });
const get = (p, token) => fetch(srv.url + p, { headers: token ? { Authorization: `Bearer ${token}` } : {} });

// Note: every unauthorised call counts towards the 5-strike IP lockout, so this file keeps them few and runs the lockout test last.
test('security headers are set on every response', async () => {
  const res = await get('/');
  assert.equal(res.status, 200);
  assert.equal(res.headers.get('x-content-type-options'), 'nosniff');
  assert.equal(res.headers.get('x-frame-options'), 'DENY');
  assert.equal(res.headers.get('referrer-policy'), 'same-origin');
});

test('admin flow: bootstrap login -> forced change -> reports', async () => {
  let res = await post('/admin/auth/login', { email: srv.ADMIN_EMAIL, password: srv.ADMIN_TOKEN });
  assert.equal(res.status, 200);
  const first = await res.json();
  assert.equal(first.mustChange, true);

  res = await get('/admin/api/report', first.token);
  assert.equal(res.status, 401, 'a session that still has to change its password cannot read reports');
  assert.equal((await res.json()).error, 'mustChange');

  res = await post('/admin/auth/password', { newPassword: 'short' }, first.token);
  assert.equal(res.status, 400);
  res = await post('/admin/auth/password', { newPassword: 'AnotherStrongPass#2026' }, first.token);
  assert.equal(res.status, 200);

  res = await get('/admin/api/report?period=quarter', first.token);
  assert.equal(res.status, 200);
  const report = await res.json();
  assert.equal(report.period, 'quarter');
  assert.ok(report.summary && Array.isArray(report.companies));

  res = await get('/admin/api/report?format=csv', first.token);
  assert.equal(res.status, 200);
  assert.match(res.headers.get('content-type'), /^text\/csv/);
  assert.match(res.headers.get('content-disposition'), /attachment; filename="report-month-\d+\.csv"/);

  res = await post('/admin/auth/logout', {}, first.token);
  assert.equal(res.status, 200);
});

test('reports and exports need a token', async () => {
  assert.equal((await get('/admin/api/report')).status, 401);
  assert.equal((await get('/admin/api/export')).status, 401);
});

test('five failed logins lock the IP out, even for the right password', async () => {
  for (let i = 0; i < 5; i++) {
    const res = await post('/admin/auth/login', { email: srv.ADMIN_EMAIL, password: `wrong-${i}` });
    assert.ok([401, 429].includes(res.status));
  }
  const res = await post('/admin/auth/login', { email: srv.ADMIN_EMAIL, password: 'AnotherStrongPass#2026' });
  assert.equal(res.status, 429);
  assert.equal((await res.json()).error, 'locked');
});
