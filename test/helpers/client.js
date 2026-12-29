// test/helpers/client.js
// Small promise helpers around socket.io-client for driving the game protocol from tests.
'use strict';
const { io } = require('socket.io-client');

function connect(url) {
  const socket = io(url, { transports: ['websocket'], forceNew: true, reconnection: false });
  return new Promise((resolve, reject) => {
    const timer = setTimeout(() => reject(new Error('socket connect timeout')), 5000);
    socket.once('connect', () => { clearTimeout(timer); resolve(socket); });
    socket.once('connect_error', err => { clearTimeout(timer); reject(err); });
  });
}

// Resolves with the first `event` payload that passes `match`, rejects after `ms`.
function waitFor(socket, event, match = () => true, ms = 5000) {
  return new Promise((resolve, reject) => {
    const onEvent = payload => { if (!match(payload)) return; cleanup(); resolve(payload); };
    const timer = setTimeout(() => { cleanup(); reject(new Error(`timeout waiting for "${event}"`)); }, ms);
    const cleanup = () => { clearTimeout(timer); socket.off(event, onEvent); };
    socket.on(event, onEvent);
  });
}

// Resolves true if `event` arrives within `ms`, false otherwise (for "must NOT happen" checks).
async function arrives(socket, event, match = () => true, ms = 800) {
  try { await waitFor(socket, event, match, ms); return true; } catch { return false; }
}

// Emits an acknowledged event and resolves with the server's callback value.
function ask(socket, event, payload, ms = 5000) {
  return socket.timeout(ms).emitWithAck(event, payload);
}

module.exports = { connect, waitFor, arrives, ask };
