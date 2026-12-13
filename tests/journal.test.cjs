const { test, before, after } = require('node:test');
const assert = require('node:assert/strict');
const { chromium } = require('playwright');

let browser;
before(async () => { browser = await chromium.launch({ channel: 'msedge' }); });
after(async () => { await browser?.close(); });

async function journal(t) {
  const page = await browser.newPage({
    httpCredentials: { username: 'admin', password: process.env.HOTEL_ADMIN_PASSWORD }
  });
  t.after(() => page.close());
  page.setDefaultTimeout(5000);
  // Подменяем только ответы журнала и списка гостей, без записи в базу.
  const guests = ['guest-01', 'guest-02'].map(id => ({ id, name: 'Иван Петров' }));
  const bookings = guests.map(({ id }, index) => ({
    id: 'booking-' + index, guestId: id, roomId: '11111111-1111-1111-1111-111111111101',
    status: 'Created', checkInDate: '2030-01-01', checkOutDate: '2030-01-05',
    totalPrice: 10000, servicesTotal: 0, grandTotal: 10000
  }));
  await page.route('**/api/guests', route => route.fulfill({ json: guests }));
  await page.route('**/api/bookings', route => route.fulfill({ json: bookings }));
  await page.goto('http://127.0.0.1:' + (process.env.HOTEL_TEST_PORT || 5282) + '/admin/#guests');
  await page.getByText('История гостя').first().click();
  const cards = page.locator('#booking-list article');
  await cards.first().waitFor();
  assert.equal(await cards.count(), 1);
  return { page, cards, field: name => page.locator('#filters [name=' + name + ']') };
}

test('Дата, статус и номер сохраняют карточку выбранного гостя среди тёзок', async t => {
  const { page, cards, field } = await journal(t);
  await field('from').fill('2030-01-02');
  assert.equal(await cards.count(), 1);
  await field('status').selectOption('Created');
  assert.equal(await cards.count(), 1);
  await field('room').selectOption('11111111-1111-1111-1111-111111111101');
  assert.equal(await cards.count(), 1);
  await page.getByText('Все брони', { exact: true }).click();
  assert.equal(await cards.count(), 2);
});

test('Обратный и пустой период скрывают результаты до исправления дат', async t => {
  const { page, cards, field } = await journal(t);
  await field('from').fill('2030-01-03');
  for (const date of ['2030-01-02', '2030-01-03']) {
    await field('to').fill(date);
    assert.equal(await cards.count(), 0);
    assert.match(await page.locator('#booking-list [role=alert]').innerText(), /позже/);
  }
  await field('to').fill('2030-01-04');
  assert.equal(await cards.count(), 1);
});

test('Enter сохраняет фильтр, а тёзки различимы в форме брони', async t => {
  const { page, cards, field } = await journal(t);
  const names = await page.locator('#booking-form [name=guestId] option').allTextContents();
  assert.notEqual(names[1], names[2]);
  await field('query').fill('Николай');
  await field('query').press('Enter');
  assert.equal(await field('query').inputValue(), 'Николай');
  assert.equal(await cards.count(), 0);
});

test('После смены дат выбор переносит только видимый период', async t => {
  const { page } = await journal(t);
  await page.click('nav a[href="#rooms"]');
  const dates = page.locator('#availability-form');
  await dates.locator('[name=checkInDate]').fill('2090-01-10');
  await dates.locator('[name=checkOutDate]').fill('2090-01-12');
  await dates.locator('button').click();
  await page.locator('#room-list').getByText(/доступен на период/).first().waitFor();
  await dates.locator('[name=checkInDate]').fill('2090-01-11');
  await page.locator('#room-list button:enabled').filter({ hasText: 'Выбрать' }).first().click();
  assert.equal(await page.inputValue('#booking-form [name=checkInDate]'), '2090-01-11');
});
