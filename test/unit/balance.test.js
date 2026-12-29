// test/unit/balance.test.js
'use strict';
const { test, afterEach } = require('node:test');
const assert = require('node:assert/strict');
const BAL = require('../../balance');

const DEFAULTS = { ...BAL.CFG };
afterEach(() => BAL.setConfig(DEFAULTS));

test('refPrice: template price wins, then the sector reference, then 20', () => {
  assert.equal(BAL.refPrice(45, 'sector.food'), 45);
  assert.equal(BAL.refPrice(0, 'sector.tech'), BAL.SECTOR_REF['sector.tech']);
  assert.equal(BAL.refPrice(undefined, 'sector.unknown'), 20);
});

test('demandMult: cheaper than the sweet spot helps a little (capped at 1.2)', () => {
  assert.equal(BAL.demandMult(1, 20), 1.2);
  const atOpt = BAL.demandMult(20 * BAL.CFG.optMult, 20);
  assert.ok(Math.abs(atOpt - 1) < 1e-9);
});

test('demandMult: pricing above the sweet spot loses customers, never below 0.1', () => {
  const opt = 20 * BAL.CFG.optMult;
  const m2x = BAL.demandMult(opt * 2, 20);
  assert.ok(m2x < 1 && m2x > 0.1);
  assert.ok(BAL.demandMult(opt * 4, 20) < m2x, 'monotonic decrease');
  assert.equal(BAL.demandMult(1e9, 20), 0.1);
});

test('demandMult: elasticity off means flat demand', () => {
  BAL.setConfig({ elasticity: 0 });
  assert.equal(BAL.demandMult(1e6, 20), 1);
});

test('setConfig: clamps to RANGES and ignores junk', () => {
  BAL.setConfig({ partnerMaxPct: 99, levelCoins: -5, optMult: 'abc', notAKnob: 1, exitMonths: '6' });
  assert.equal(BAL.CFG.partnerMaxPct, BAL.RANGES.partnerMaxPct[1], 'founder always keeps control');
  assert.equal(BAL.CFG.levelCoins, BAL.RANGES.levelCoins[0]);
  assert.equal(BAL.CFG.optMult, DEFAULTS.optMult);
  assert.equal(BAL.CFG.exitMonths, 6, 'numeric strings are accepted');
  assert.equal(Object.hasOwn(BAL.CFG, 'notAKnob'), false);
});

test('setConfig: every default sits inside its range', () => {
  for (const [k, [lo, hi]] of Object.entries(BAL.RANGES)) {
    assert.ok(DEFAULTS[k] >= lo && DEFAULTS[k] <= hi, `${k}=${DEFAULTS[k]} outside [${lo}, ${hi}]`);
  }
});
