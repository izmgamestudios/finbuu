// test/unit/reports.test.js
'use strict';
const { test } = require('node:test');
const assert = require('node:assert/strict');
const R = require('../../reports');

const company = (over = {}) => ({ id: 'c1', name: 'Kafe', nameKey: 'tpl.cafe', workspace: 'home', isNpc: false, cash: 1000, sales: 0,
  founders: ['p1'], employees: [], benefits: {}, performance: 1, ...over });

test('calendar: 30-day months, 360-day years, quarters', () => {
  assert.deepEqual(R.calendar(1), { day: 1, year: 1, month: 1, quarter: 1, monthKey: 'Y1-M01', quarterKey: 'Y1-Q1', yearKey: 'Y1' });
  assert.equal(R.calendar(30).monthKey, 'Y1-M01');
  assert.equal(R.calendar(31).monthKey, 'Y1-M02');
  assert.equal(R.calendar(91).quarterKey, 'Y1-Q2');
  assert.equal(R.calendar(360).monthKey, 'Y1-M12');
  assert.equal(R.calendar(361).yearKey, 'Y2');
});

test('track: ignores unknown ledger types and non-finite amounts', () => {
  const c = company();
  R.track(c, 'revenue', 120);
  R.track(c, 'revenue', NaN);
  R.track(c, 'revenue', Infinity);
  R.track(c, 'hackerField', 999);
  R.track(c, '__proto__', 1);
  assert.equal(c.fin.today.revenue, 120);
  assert.equal(Object.hasOwn(c.fin.today, 'hackerField'), false);
});

test('closeDay: rolls the ledger into daily and monthly history', () => {
  const c = company();
  const st = { day: 0, companies: { c1: c }, players: {} };
  R.track(c, 'revenue', 100); R.track(c, 'expenses', 40);
  R.closeDay(st);
  assert.equal(st.day, 1);
  assert.equal(c.fin.foundedDay, 1);
  assert.equal(c.fin.daily.at(-1).revenue, 100);
  assert.equal(c.fin.today.revenue, 0, 'today resets after close');
  const m = c.fin.monthly['Y1-M01'];
  assert.equal(m.revenue, 100);
  assert.equal(m.expenses, 40);
  assert.equal(m.days, 1);
});

test('closeDay: keeps at most 90 days of daily history', () => {
  const c = company();
  const st = { day: 0, companies: { c1: c }, players: {} };
  for (let i = 0; i < 120; i++) R.closeDay(st);
  assert.equal(c.fin.daily.length, 90);
  assert.equal(c.fin.daily[0].day, 31);
});

test('aggregate: month / quarter / year buckets with profit', () => {
  const c = company();
  const st = { day: 0, companies: { c1: c }, players: {} };
  for (let d = 0; d < 120; d++) { R.track(c, 'revenue', 10); R.track(c, 'expenses', 4); R.closeDay(st); }
  const months = R.aggregate(c.fin, 'month');
  assert.equal(months.length, 4);
  assert.equal(months[0].revenue, 300);
  assert.equal(months[0].profit, 180);
  const quarters = R.aggregate(c.fin, 'quarter');
  assert.deepEqual(quarters.map(q => q.period), ['Y1-Q1', 'Y1-Q2']);
  assert.equal(quarters[0].revenue, 900);
  assert.equal(R.aggregate(c.fin, 'year')[0].revenue, 1200);
  assert.deepEqual(R.aggregate(undefined), []);
});

test('analyze: bankrupt companies score 0', () => {
  const a = R.analyze(company({ status: 'bankrupt' }), 10);
  assert.equal(a.status, 'bankrupt');
  assert.equal(a.score, 0);
  assert.equal(a.investable, false);
});

test('analyze: a loss-making company with little cash is at risk', () => {
  const c = company({ cash: 100 });
  const st = { day: 0, companies: { c1: c }, players: {} };
  for (let d = 0; d < 90; d++) { R.track(c, 'revenue', 5); R.track(c, 'expenses', 20); R.closeDay(st); }
  const a = R.analyze(c, st.day);
  assert.equal(a.status, 'atRisk');
  assert.ok(a.runwayMonths < 3);
  assert.ok(a.score >= 0 && a.score <= 100);
});

test('analyze: cash above EXIT_CASH with growth is exit-ready', () => {
  const c = company({ cash: R.EXIT_CASH + 1 });
  const st = { day: 0, companies: { c1: c }, players: {} };
  for (let d = 0; d < 180; d++) { R.track(c, 'revenue', d < 90 ? 10 : 50); R.track(c, 'expenses', 5); R.closeDay(st); }
  const a = R.analyze(c, st.day);
  assert.equal(a.status, 'exitReady');
  assert.equal(a.investable, true);
});

test('toCSV: quotes separators and neutralises spreadsheet formulas in player-controlled text', () => {
  const evil = company({ name: '=HYPERLINK("http://evil.example","x")' });
  const comma = company({ id: 'c2', name: 'Ali, Veli; "Ortak"' });
  const plus = company({ id: 'c3', name: '+cmd|calc' });
  const st = { id: 'room1', day: 0, companies: { c1: evil, c2: comma, c3: plus }, players: {} };
  for (let d = 0; d < 3; d++) { for (const c of [evil, comma, plus]) R.track(c, 'expenses', 7); R.closeDay(st); }
  const csv = R.toCSV(R.fullReport({ room1: st }));
  assert.ok(csv.startsWith('\uFEFF'), 'BOM for Excel');
  const cells = csv.split('\n').slice(1).map(line => line.split(',')[2]);
  for (const cell of cells) assert.equal(/^"?[=+\-@]/.test(cell), false, `formula survived: ${cell}`);
  assert.ok(csv.includes('"Ali, Veli; ""Ortak"""'), 'separators and quotes are escaped');
  assert.ok(csv.includes(',-21,'), 'a numeric loss (3 days x -7) is not prefixed like text');
  assert.ok(csv.includes(`"'=HYPERLINK(""http://evil.example""`), 'the formula is kept as visible text');
});
