// test/unit/auth.test.js
// Admin auth: bootstrap password, forced change, session invalidation. Runs against a temp data dir.
'use strict';
const { test, before, after } = require('node:test');
const assert = require('node:assert/strict');
const fs = require('node:fs');
const os = require('node:os');
const path = require('node:path');

const dir = fs.mkdtempSync(path.join(os.tmpdir(), 'finbuu-auth-'));
process.env.FINBUU_DATA_DIR = dir; // must be set before auth.js (via paths.js) is loaded
const { createAuth } = require('../../auth');

const EMAIL = 'Admin@Test.Local';
const BOOT = 'bootstrap-token-123456';
let auth;
before(() => { auth = createAuth({ adminEmail: EMAIL, bootstrapPassword: BOOT }); });
after(() => fs.rmSync(dir, { recursive: true, force: true }));

test('first login: bootstrap password works and forces a change', () => {
  assert.equal(auth.login(EMAIL, 'wrong-password'), null);
  assert.equal(auth.login('someone@else.local', BOOT), null);
  const s = auth.login(' admin@test.local ', BOOT);
  assert.ok(s?.token);
  assert.equal(s.mustChange, true);
  assert.equal(auth.session(s.token).mustChange, true);
});

test('changePassword: rejects short, bootstrap-equal and unauthenticated changes', () => {
  const s = auth.login(EMAIL, BOOT);
  assert.equal(auth.changePassword(s.token, 'short'), 'tooShort');
  assert.equal(auth.changePassword(s.token, BOOT), 'sameAsBootstrap');
  assert.equal(auth.changePassword('not-a-token', 'a-very-long-password'), 'unauthorized');
});

test('changePassword: stores a salted hash (never the password) and retires the bootstrap password', () => {
  const s1 = auth.login(EMAIL, BOOT);
  const s2 = auth.login(EMAIL, BOOT);
  assert.equal(auth.changePassword(s1.token, 'NewStrongPassword#1'), 'ok');

  const file = path.join(dir, 'admin.json');
  const raw = fs.readFileSync(file, 'utf8');
  assert.equal(raw.includes('NewStrongPassword#1'), false, 'plaintext password must not be stored');
  const rec = JSON.parse(raw);
  assert.match(rec.salt, /^[0-9a-f]{32}$/);
  assert.match(rec.hash, /^[0-9a-f]{128}$/);
  if (process.platform !== 'win32') assert.equal(fs.statSync(file).mode & 0o777, 0o600);

  assert.equal(auth.session(s1.token).mustChange, false, 'current session continues');
  assert.equal(auth.session(s2.token), null, 'other sessions are logged out');
  assert.equal(auth.login(EMAIL, BOOT), null, 'bootstrap password no longer works');
  assert.equal(auth.login(EMAIL, 'NewStrongPassword#1').mustChange, false);
});

test('logout ends the session', () => {
  const s = auth.login(EMAIL, 'NewStrongPassword#1');
  auth.logout(s.token);
  assert.equal(auth.session(s.token), null);
});

test('an unconfigured admin email never authenticates', () => {
  const none = createAuth({ adminEmail: '', bootstrapPassword: BOOT });
  assert.equal(none.configured, false);
  assert.equal(none.login('', BOOT), null);
});
