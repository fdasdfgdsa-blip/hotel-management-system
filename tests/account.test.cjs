const { test } = require('node:test');
const assert = require('node:assert/strict');
const { chromium } = require('playwright');
const { randomUUID } = require('node:crypto');

// Только отдельная тестовая база: сценарий создаёт гостя и отменённую бронь.
test('Вход из другого браузера и выход на первом устройстве', async t => {
  const port = process.env.HOTEL_TEST_PORT;
  assert.ok(port, 'Укажите HOTEL_TEST_PORT для отдельного тестового сервера');
  const browser = await chromium.launch({channel:'msedge'});
  t.after(() => browser.close());
  const first = await browser.newPage();
  const second = await browser.newPage({viewport:{width:390,height:844}});
  const email = randomUUID()+'@example.org', password = randomUUID();
  const date = days => new Date(Date.now()+10800000+days*86400000).toISOString().slice(0,10);
  for(const page of [first,second]) {
    page.setDefaultTimeout(5000);
    await page.goto('http://127.0.0.1:'+port+'/');
  }
  await first.click('#signup');
  await first.fill('#register [name=name]','Анна');
  await first.fill('#register [name=email]',email);
  await first.fill('#register [name=password]',password);
  await first.click('#register button');
  await first.fill('[name=arrival]',date(0));
  await first.fill('[name=departure]',date(2));
  await first.click('#book button');
  await first.locator('#rooms article').filter({hasText:'Номер 101'}).locator('button').click();
  await first.locator('#mine article').waitFor();
  await second.fill('#login [name=email]',email);
  await second.fill('#login [name=password]',password);
  await second.click('#login button');
  await second.locator('#mine article').waitFor();
  assert.match(await second.innerText('#mine'),/Номер 101/);
  assert.ok(await second.evaluate(()=>document.documentElement.scrollWidth<=innerWidth));
  await first.click('#logout');
  await first.locator('#login').waitFor();
  await second.reload();
  await second.getByText('Отменить бронь').click();
  await second.getByText('Отменён',{exact:true}).waitFor();
  await first.reload();
  await first.locator('#login').waitFor();
  assert.equal(await first.locator('#mine article').count(),0);
});

test('Администратор возвращает номер из архива без потери тарифа', async t => {
  const port = process.env.HOTEL_TEST_PORT;
  assert.ok(port && process.env.HOTEL_ADMIN_PASSWORD);
  const browser = await chromium.launch({channel:'msedge'});
  t.after(() => browser.close());
  const page = await browser.newPage({
    httpCredentials:{username:'admin',password:process.env.HOTEL_ADMIN_PASSWORD}
  });
  page.setDefaultTimeout(6000);
  await page.goto('http://127.0.0.1:'+port+'/admin/');
  await page.waitForSelector('#room-list article');
  await page.click('#catalog summary');
  const number = 'T'+randomUUID().slice(0,8);
  await page.selectOption('#room-form select',{label:'Люкс'});
  for (const [field,value] of Object.entries({number,pricePerNight:'3210',floor:'3',capacity:'2'})) {
    await page.fill('#room-form [name='+field+']',value);
  }
  await page.click('#save-room');
  const row=page.locator('#room-list article').filter({hasText:number});
  await row.waitFor();
  const original=await row.innerText();
  page.once('dialog',dialog=>dialog.accept());
  await row.getByText('В архив').click();
  await row.waitFor({state:'detached'});
  await page.click('#archive summary');
  const hidden=page.locator('#archive-list article').filter({hasText:number});
  await hidden.getByText('Восстановить').click();
  await row.waitFor();
  assert.equal(await row.innerText(),original);
  assert.equal(await hidden.count(),0);
});
