// paths.js
// Where the server keeps its runtime state (admin login, rooms, accounts, admin-tuned configs).
// Defaults to ./data; FINBUU_DATA_DIR points it elsewhere so tests (and extra local instances) never touch real data.
'use strict';
const path = require('path');

const DATA_DIR = process.env.FINBUU_DATA_DIR ? path.resolve(process.env.FINBUU_DATA_DIR) : path.join(__dirname, 'data');

module.exports = { DATA_DIR };
