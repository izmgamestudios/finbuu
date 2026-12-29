// test/integration/rooms.test.js
// Server-authoritative game flows over the real socket protocol: solo, multiplayer rooms, PIN checks, chat, founding.
'use strict';
const { test, before, after } = require('node:test');
const assert = require('node:assert/strict');
const { startServer } = require('../helpers/server');
const { connect, waitFor, arrives, ask } = require('../helpers/client');

let srv;
const sockets = [];
const client = async () => { const s = await connect(srv.url); sockets.push(s); return s; };

before(async () => { srv = await startServer(); });
after(async () => { sockets.forEach(s => s.disconnect()); await srv?.stop(); });

test('solo: startSolo joins a private street and streams state', async () => {
  const s = await client();
  const joined = waitFor(s, 'joined');
  const state = waitFor(s, 'state', st => st.mode === 'solo');
  s.emit('startSolo', { name: 'Solo Tester', city: 'istanbul' });
  const j = await joined;
  assert.match(j.roomId, /^solo-\d{6}$/);
  assert.equal(j.mode, 'solo');
  assert.equal(j.pin, null, 'a solo street must never expose a PIN');
  const st = await state;
  assert.equal(st.players[s.id].name, 'Solo Tester');
  // SEED.startCoins (1000) + day-1 login streak bonus (BAL.CFG.streakCoin x 1 = 10)
  assert.equal(st.players[s.id].coins, 1010);
});

test('solo: founding a home-office company charges no deposit and lists the player as founder', async () => {
  const s = await client();
  s.emit('startSolo', { name: 'Founder', city: 'istanbul' });
  await waitFor(s, 'joined');
  const before = await waitFor(s, 'state');
  const ownBefore = Object.values(before.companies).filter(c => c.founders.includes(s.id));
  assert.equal(ownBefore.length, 0);

  s.emit('found', { workspace: 'home', templateIdx: 0, name: 'Test Studio' });
  const after = await waitFor(s, 'state', st => Object.values(st.companies).some(c => c.founders.includes(s.id)));
  const mine = Object.values(after.companies).filter(c => c.founders.includes(s.id));
  assert.equal(mine.length, 1);
  assert.equal(mine[0].name, 'Test Studio');
  assert.equal(mine[0].workspace, 'home');
  assert.equal(after.players[s.id].coins, before.players[s.id].coins, 'home office deposit is 0');
});

test('found: an unknown workspace is rejected without creating a company', async () => {
  const s = await client();
  s.emit('startSolo', { name: 'Hacker', city: 'istanbul' });
  await waitFor(s, 'joined');
  const st0 = await waitFor(s, 'state');
  s.emit('found', { workspace: '__proto__', templateIdx: 0 });
  s.emit('found', { workspace: 'castle', templateIdx: 0 });
  const created = await arrives(s, 'state', st => Object.values(st.companies).some(c => c.founders.includes(s.id)), 1200);
  assert.equal(created, false);
  assert.equal(Object.keys(st0.companies).length > 0, true, 'NPC companies still exist');
});

test('solo: chat is disabled', async () => {
  const s = await client();
  s.emit('startSolo', { name: 'Quiet', city: 'istanbul' });
  await waitFor(s, 'joined');
  s.emit('chat', { text: 'anyone?' });
  assert.equal(await arrives(s, 'chat'), false);
});

test('multiplayer: create a room, join with the PIN, chat reaches both players', async () => {
  const host = await client();
  host.emit('createRoom', { name: 'Host', pin: '4821', city: 'istanbul', listed: true });
  const room = await waitFor(host, 'joined');
  assert.match(room.roomId, /^\d{6}$/);
  assert.equal(room.mode, 'multiplayer');
  assert.equal(room.pin, '4821');

  const guest = await client();
  const listing = await ask(guest, 'listRooms', null);
  const listed = listing.rooms.find(r => r.id === room.roomId);
  assert.ok(listed, 'listed room shows in the open rooms list');
  assert.equal(listed.players, 1);
  assert.equal(JSON.stringify(listing).includes('4821'), false, 'the open rooms list never leaks the PIN');

  guest.emit('joinRoom', { roomId: room.roomId, pin: '4821', name: 'Guest' });
  const gj = await waitFor(guest, 'joined');
  assert.equal(gj.roomId, room.roomId);
  const both = await waitFor(host, 'state', st => Object.keys(st.players).length === 2);
  assert.deepEqual(Object.values(both.players).map(p => p.name).sort(), ['Guest', 'Host']);

  const hostGets = waitFor(host, 'chat', m => m.text === 'Merhaba!');
  const guestGets = waitFor(guest, 'chat', m => m.text === 'Merhaba!');
  host.emit('chat', { text: 'Merhaba!' });
  const [m1, m2] = await Promise.all([hostGets, guestGets]);
  assert.equal(m1.by, 'Host');
  assert.equal(m2.id, m1.id);
});

test('multiplayer: an unlisted room stays out of the open rooms list', async () => {
  const host = await client();
  host.emit('createRoom', { name: 'Hidden', pin: '1357', city: 'istanbul', listed: false });
  const room = await waitFor(host, 'joined');
  const other = await client();
  const listing = await ask(other, 'listRooms', null);
  assert.equal(listing.rooms.some(r => r.id === room.roomId), false);
});

test('multiplayer: wrong PIN is refused and repeated failures are throttled', async () => {
  const host = await client();
  host.emit('createRoom', { name: 'Host2', pin: '2468', city: 'istanbul' });
  const room = await waitFor(host, 'joined');

  const intruder = await client();
  for (let i = 0; i < 5; i++) {
    const toast = waitFor(intruder, 'toast');
    intruder.emit('joinRoom', { roomId: room.roomId, pin: '0000', name: 'Intruder' });
    assert.equal(await toast, 'toast.wrongPin');
  }
  const throttled = waitFor(intruder, 'toast');
  intruder.emit('joinRoom', { roomId: room.roomId, pin: '2468', name: 'Intruder' });
  assert.equal(await throttled, 'toast.tooManyTries', 'even the right PIN is refused after 5 failures');
  assert.equal(await arrives(intruder, 'joined'), false);
});

test('multiplayer: joining an unknown or solo room is refused', async () => {
  const solo = await client();
  solo.emit('startSolo', { name: 'Private', city: 'istanbul' });
  const sj = await waitFor(solo, 'joined');

  const s = await client();
  let toast = waitFor(s, 'toast');
  s.emit('joinRoom', { roomId: '999999', pin: '1234', name: 'X' });
  assert.equal(await toast, 'toast.roomNotFound');
  toast = waitFor(s, 'toast');
  s.emit('joinRoom', { roomId: sj.roomId, pin: '', name: 'X' });
  assert.equal(await toast, 'toast.roomNotFound', 'solo streets cannot be joined');
});

test('names are sanitised and capped at 20 characters', async () => {
  const s = await client();
  s.emit('startSolo', { name: '<img src=x onerror=alert(1)>ÇokUzunBirOyuncuAdi', city: 'istanbul' });
  await waitFor(s, 'joined');
  const st = await waitFor(s, 'state');
  const name = st.players[s.id].name;
  assert.ok(name.length <= 20, `name too long: ${name}`);
  assert.equal(/[<>]/.test(name), false, `markup survived: ${name}`);
});

test('demo day: pitchGet answers for the founder of the company only', async () => {
  const owner = await client();
  owner.emit('createRoom', { name: 'Owner', pin: '9753', city: 'istanbul' });
  const room = await waitFor(owner, 'joined');
  owner.emit('found', { workspace: 'home', templateIdx: 0, name: 'Pitch Co' });
  const st = await waitFor(owner, 'state', x => Object.values(x.companies).some(c => c.founders.includes(owner.id)));
  const company = Object.values(st.companies).find(c => c.founders.includes(owner.id));
  assert.equal(company.canvas, undefined, 'the public snapshot never carries the canvas');
  assert.equal(company.pitch, undefined, 'the public snapshot never carries the pitch');

  owner.emit('saveCanvas', { cid: company.id, canvas: { valueProps: 'Gizli değer önerisi' }, pitch: 'Gizli pitch metni' });
  await waitFor(owner, 'toast', t => t === 'toast.saved');
  const data = await ask(owner, 'pitchGet', { cid: company.id });
  assert.equal(data.canvas.valueProps, 'Gizli değer önerisi');
  assert.equal(data.pitch, 'Gizli pitch metni');

  const other = await client();
  other.emit('joinRoom', { roomId: room.roomId, pin: '9753', name: 'Other' });
  await waitFor(other, 'joined');
  assert.equal(await ask(other, 'pitchGet', { cid: company.id }), null, 'a non-founder in the same room gets nothing');
  other.emit('saveCanvas', { cid: company.id, pitch: 'overwritten' });
  assert.equal((await ask(owner, 'pitchGet', { cid: company.id })).pitch, 'Gizli pitch metni', 'a non-founder cannot overwrite it');
});
