// test/e2e/smoke.test.js
// Browser smoke tests: the main player journeys must work end to end and never throw in the page.
// Run with `npm run test:e2e` (needs a Chromium for Playwright: `npx playwright install chromium`).
'use strict';
const { test, before, after, afterEach } = require('node:test');
const assert = require('node:assert/strict');
const { chromium, devices } = require('playwright');
const { startServer } = require('../helpers/server');

let srv, browser;
const pageErrors = [];
const contexts = [];

before(async () => {
  srv = await startServer();
  browser = await chromium.launch(process.env.PW_CHROMIUM_PATH ? { executablePath: process.env.PW_CHROMIUM_PATH } : {});
});
after(async () => { await browser?.close(); await srv?.stop(); });
afterEach(async () => {
  await Promise.all(contexts.splice(0).map(c => c.close()));
  const errs = pageErrors.splice(0);
  assert.deepEqual(errs, [], 'no uncaught page errors or failed requests');
});

async function openGame(opts = { viewport: { width: 1440, height: 900 } }) {
  const ctx = await browser.newContext({ locale: 'tr-TR', ...opts });
  contexts.push(ctx);
  const page = await ctx.newPage();
  page.on('pageerror', e => pageErrors.push(`pageerror: ${e.message}`));
  page.on('response', r => { if (r.status() >= 500) pageErrors.push(`${r.status()} ${r.url()}`); });
  await page.goto(srv.url);
  // ready once the server seed has filled the city list (the mode screen is drawn again at that moment)
  await page.waitForFunction(() => document.querySelectorAll('#modalBody select option').length > 1);
  return page;
}
const modalText = page => page.locator('#modalBody').innerText();
const modalOpen = page => page.evaluate(() => getComputedStyle(document.getElementById('modal')).display !== 'none');

async function startSolo(page, name = 'Test Oyuncu') {
  await page.locator('#modalBody input').first().fill(name);
  await page.locator('#modalBody button', { hasText: 'Solo Başla' }).click();
  await page.waitForFunction(() => getComputedStyle(document.getElementById('modal')).display === 'none');
}
// every toast the page shows, in order, so a failing step can say what the game told the player
async function recordToasts(page) {
  await page.evaluate(() => {
    window.__toasts = [];
    const t = document.getElementById('toast');
    new MutationObserver(() => window.__toasts.push(t.textContent)).observe(t, { childList: true, characterData: true, subtree: true });
  });
}

async function foundViaAdvisor(page) {
  // "OK" on the first suggestion walks the avatar to the Digital Plaza and founds a home office there;
  // the finance panel's company picker (#finCompany) only gets an option once the server confirms the company.
  await page.locator('#advOk').click();
  await page.waitForFunction(() => document.getElementById('finCompany').options.length > 0, null, { timeout: 20000 });
  if (await modalOpen(page)) await page.keyboard.press('Escape');
}

test('solo: start a street, see the HUD, found a company with the advisor', async () => {
  const page = await openGame();
  assert.match(await modalText(page), /Oyun Modu Seç/);
  await startSolo(page);
  await assert.doesNotReject(page.locator('#hud .chip').first().waitFor({ state: 'visible' }));
  assert.ok(await page.locator('#hud .chip').count() >= 6, 'HUD shows money, cash, customers, staff, today, month');
  assert.match(await page.locator('#day').innerText(), /İstanbul/);
  await foundViaAdvisor(page);
  assert.equal(await page.locator('#finEmpty').innerText(), '', 'the "no company yet" note is gone');
});

test('multiplayer: host creates a room, guest joins with code + PIN, chat flows both ways', async () => {
  const host = await openGame();
  await host.locator('#modalBody input').first().fill('Ayşe');
  await host.locator('#modalBody input[placeholder^="Oda şifresi"]').fill('4821');
  await host.locator('#modalBody button', { hasText: 'Oda Kur' }).click();
  await host.locator('#roomInfo', { hasText: /\d{6}/ }).waitFor();
  const info = await host.locator('#roomInfo').innerText();
  const code = info.match(/\d{6}/)?.[0];
  assert.ok(code, `room code shown: ${info}`);
  assert.match(info, /4821/);

  // regression (S37): on desktop the room bar sat under the fixed left rail and the code was clipped
  const overlap = await host.evaluate(() => {
    const bar = document.getElementById('roomBar').getBoundingClientRect();
    const rail = document.querySelector('nav').getBoundingClientRect();
    return getComputedStyle(document.querySelector('nav')).position === 'fixed' && bar.left < rail.right - 1;
  });
  assert.equal(overlap, false, 'room bar must start right of the desktop rail');

  const guest = await openGame();
  await guest.locator('#modalBody input').first().fill('Mert');
  await guest.locator('#modalBody input[placeholder^="Oda kodu"]').fill(code);
  await guest.locator('#modalBody input[placeholder="Şifre"]').fill('4821');
  await recordToasts(guest);
  const sent = await guest.evaluate(() => [...document.querySelectorAll('#modalBody input')].map(i => `${i.placeholder}=${i.value}`));
  await guest.locator('#modalBody button', { hasText: 'Odaya Katıl' }).click();
  await guest.locator('#roomInfo', { hasText: code }).waitFor({ timeout: 15000 }).catch(async e => {
    // keep the evidence: what the form held, what the server answered, and the server's own log
    throw new Error(`guest did not join ${code}. form: ${JSON.stringify(sent)}; toasts: ${JSON.stringify(await guest.evaluate(() => window.__toasts))}; ` +
      `roomInfo: ${JSON.stringify(await guest.locator('#roomInfo').innerText().catch(() => null))}; modal: ${JSON.stringify((await modalText(guest)).slice(0, 300))}; server log tail: ${srv.logs().slice(-1500)}`, { cause: e });
  });
  assert.match(await guest.locator('#roomInfo').innerText(), new RegExp(code));

  await host.locator('#chatInput').fill('Merhaba Mert');
  await host.locator('#chatSend').click();
  await guest.locator('#chatList', { hasText: 'Merhaba Mert' }).waitFor();
  await guest.waitForTimeout(1600); // server chat rate limit is 1.5 s per player
  await guest.locator('#chatInput').fill('Selam Ayşe');
  await guest.locator('#chatSend').click();
  await host.locator('#chatList', { hasText: 'Selam Ayşe' }).waitFor();
});

test('slow connection: what the player typed on the mode screen survives the late seed', async () => {
  // Hold every server -> client socket frame until the form is filled, as on a slow network, then release them.
  const ctx = await browser.newContext({ locale: 'tr-TR', viewport: { width: 1440, height: 900 } });
  contexts.push(ctx);
  let release;
  const gate = new Promise(r => { release = r; });
  await ctx.routeWebSocket(/\/socket\.io\//, ws => {
    const server = ws.connectToServer();
    server.onMessage(m => gate.then(() => ws.send(m)));
    ws.onMessage(m => server.send(m));
  });
  const page = await ctx.newPage();
  page.on('pageerror', e => pageErrors.push(`pageerror: ${e.message}`));
  await page.goto(srv.url);
  await page.locator('#modalBody input').first().waitFor({ state: 'visible' });

  await page.locator('#modalBody input').first().fill('Yavaş Ağ');
  await page.locator('#modalBody input[placeholder^="Oda kodu"]').fill('123456');
  await page.locator('#modalBody input[placeholder="Şifre"]').fill('9876');
  release();
  // the seed re-renders the mode screen with the city list; wait until the cities are there
  await page.waitForFunction(() => document.querySelectorAll('#modalBody select option').length > 1, null, { timeout: 10000 });
  await page.waitForTimeout(300);
  assert.equal(await page.locator('#modalBody input').first().inputValue(), 'Yavaş Ağ');
  assert.equal(await page.locator('#modalBody input[placeholder^="Oda kodu"]').inputValue(), '123456');
  assert.equal(await page.locator('#modalBody input[placeholder="Şifre"]').inputValue(), '9876');
});

test('multiplayer: a wrong PIN keeps the player on the mode screen', async () => {
  const host = await openGame();
  await host.locator('#modalBody input[placeholder^="Oda şifresi"]').fill('1111');
  await host.locator('#modalBody button', { hasText: 'Oda Kur' }).click();
  await host.locator('#roomInfo', { hasText: /\d{6}/ }).waitFor();
  const code = (await host.locator('#roomInfo').innerText()).match(/\d{6}/)[0];

  const guest = await openGame();
  await guest.locator('#modalBody input[placeholder^="Oda kodu"]').fill(code);
  await guest.locator('#modalBody input[placeholder="Şifre"]').fill('2222');
  await guest.locator('#modalBody button', { hasText: 'Odaya Katıl' }).click();
  await guest.waitForTimeout(800);
  assert.equal(await modalOpen(guest), true);
  assert.equal(await guest.locator('#roomBar').isVisible(), false);
});

test('demo day: the building lists project floors and the company panel opens the business model canvas', async () => {
  const page = await openGame();
  await startSolo(page);
  await foundViaAdvisor(page);
  await page.locator('#mapBtn').click();
  // the avatar walks to the far end of the street (~25 s at walking speed), then the building opens
  const t0 = Date.now();
  await page.locator('#mmList button', { hasText: 'Demo Day' }).click();
  await page.locator('#mmClose').click(); // the walk continues; an open minimap would sit over the building's modal
  await page.waitForFunction(() => /Demo Day/.test(document.getElementById('modalBody').innerText) && getComputedStyle(document.getElementById('modal')).display !== 'none', null, { timeout: 60000 });
  console.log(`# walked to Demo Day in ${Date.now() - t0} ms`);
  assert.match(await modalText(page), /Proje Katları/);

  await page.locator('#modalBody button', { hasText: 'Demo Day paneli' }).click();
  await page.locator('#modalBody', { hasText: 'Yatırım Merkezi' }).waitFor();
  await page.locator('#modalBody button', { hasText: 'İş Modeli Kanvası' }).click();
  await page.waitForFunction(() => document.querySelectorAll('#modalBody textarea').length >= 9);
  assert.ok(await page.locator('#modalBody textarea').count() >= 9, 'all 9 canvas blocks are editable');
});

test('mobile: bottom navigation and touch controls, no horizontal overflow', async () => {
  const page = await openGame({ ...devices['iPhone 13'] });
  await startSolo(page, 'Mobil');
  assert.equal(await page.locator('nav').isVisible(), true);
  assert.equal(await page.locator('#joy').isVisible(), true, 'joystick is shown on touch devices');
  const overflow = await page.evaluate(() => document.documentElement.scrollWidth - window.innerWidth);
  assert.ok(overflow <= 1, `page scrolls sideways by ${overflow}px`);
  const rail = await page.evaluate(() => getComputedStyle(document.querySelector('nav')).flexDirection);
  assert.notEqual(rail, 'column', 'phones get the bottom bar, not the desktop rail');
});

test('admin: login page signs in with the bootstrap password and asks for a new one', async () => {
  const ctx = await browser.newContext({ locale: 'tr-TR', viewport: { width: 1280, height: 800 } });
  contexts.push(ctx);
  const page = await ctx.newPage();
  page.on('pageerror', e => pageErrors.push(`pageerror: ${e.message}`));
  await page.goto(srv.url + '/admin.html');
  await page.locator('#email').fill(srv.ADMIN_EMAIL);
  await page.locator('#password').fill(srv.ADMIN_TOKEN);
  await page.locator('#loginBtn').click();
  await page.locator('#newPw').waitFor({ state: 'visible' });
  await page.locator('#newPw').fill('AdminE2EPassword#1');
  await page.locator('#newPw2').fill('AdminE2EPassword#1');
  await page.locator('#pwBtn').click();
  await page.locator('#tabs').waitFor({ state: 'visible' });
  await page.locator('#kpis').waitFor({ state: 'visible' });
});
