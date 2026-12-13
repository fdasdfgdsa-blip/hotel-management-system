import { totals, serviceLine, prepareServiceDate } from '/charges.js';
const get = id => document.getElementById(id);
const errors = {
  INVALID_QUANTITY: 'Введите целое количество от 1 до 100.',
  STALE_ROOM: 'Номер изменился. Проверьте обновлённый тариф перед повторной бронью.',
  ROOM_NOT_FOUND: 'Номер больше недоступен.', ROOM_NOT_AVAILABLE: 'Номер уже занят.', INVALID_BOOKING_PERIOD: 'Проверьте даты.',
  INVALID_SERVICE_DATE: 'Выберите будущее время в пределах проживания.', SERVICE_ALREADY_ADDED: 'Эта услуга уже добавлена.',
  INVALID_BOOKING_STATUS: 'Операция недоступна для текущего статуса.' };
const statuses = {Created:'Забронирован', CheckedIn:'Гость заселён', CheckedOut:'Проживание завершено', Cancelled:'Отменён'};
let guest, rooms, services;
async function api(url, method='GET', data) {
  const response = await fetch(url, {method, headers:data ? {'Content-Type':'application/json'} : {}, body:JSON.stringify(data)});
  if (!response.ok) {
    const body = await response.json().catch(() => ({}));
    const error = new Error(errors[body.errorCode] || 'Не удалось выполнить операцию. Проверьте данные.');
    error.code = body.errorCode;
    throw error;
  }
  return response.json();
}
function node(tag,text) {
  const item=document.createElement(tag);
  if(text !== undefined) item.textContent=text;
  return item;
}
function handle(button, action) {
  return async event => {
    event.preventDefault();
    button.disabled=true;
    get('message').textContent='';
    try { await action(); } catch(error) { get('message').textContent=error.message; }
    finally { button.disabled=false; }
  };
}
function button(label, action) {
  const item=node('button',label);
  item.addEventListener('click',handle(item,action));
  return item;
}
let searchId = 0;
async function search() {
  const request = ++searchId;
  const checkInDate=get('book').arrival.value, checkOutDate=get('book').departure.value;
  const list=get('rooms');
  list.replaceChildren();
  if (!checkInDate || !checkOutDate || checkInDate >= checkOutDate) throw new Error('Выезд должен быть позже заезда.');
  const catalog = await api('/api/rooms');
  if (request !== searchId) return;
  rooms = catalog;
  for(const room of catalog) {
    const query=new URLSearchParams({checkInDate,checkOutDate});
    let available;
    try {
      ({available} = await api('/api/rooms/'+room.id+'/availability?'+query));
    } catch (error) {
      if (error.code === 'ROOM_NOT_FOUND') continue;
      throw error;
    }
    if (request !== searchId) return;
    if (!available) continue;
    const card=node('article'); card.className='card';
    card.append(node('h3','Номер '+room.number),node('p',room.categoryName+' · '+room.pricePerNight+' ₽ за ночь'));
    card.append(button('Забронировать',async () => {
      if(!guest) throw new Error('Сначала введите имя и откройте кабинет.');
      try {
        await api('/guest-api/bookings','POST',{roomId:room.id,roomRevision:room.revision,checkInDate,checkOutDate});
      } catch (error) {
        if (['ROOM_NOT_AVAILABLE','ROOM_NOT_FOUND','STALE_ROOM'].includes(error.code)) await search();
        throw error;
      }
      await refresh(); await search(); get('message').textContent='Бронирование создано.';
    }));
    list.append(card);
  }
  if(request === searchId && !list.children.length) list.append(node('p','На выбранные даты свободных номеров нет.'));
}
async function refresh() {
  ({guest}=await api('/guest-api/me'));
  get('register').hidden=Boolean(guest);
  get('who').textContent=guest ? 'Гость: '+guest.name : '';
  const mine=get('mine'); mine.replaceChildren();
  const bookings=guest ? await api('/guest-api/bookings') : [];
  for(const booking of bookings) {
    const path='/guest-api/bookings/'+booking.id;
    const card=node('article'); card.className='card';
    card.append(node('h3','Номер '+(booking.roomNumber ?? rooms.find(r=>r.id===booking.roomId)?.number ?? 'в архиве')),
      node('p',booking.checkInDate+' — '+booking.checkOutDate+' · '+totals(booking)),
      node('p',statuses[booking.status]));
    for(const ordered of await api(path+'/services')) card.append(serviceLine(ordered, booking, path+'/services',api,refresh, message => get('message').textContent=message));
    if(['Created','CheckedIn'].includes(booking.status)) {
      const row=node('div'); row.className='fields';
      const select=node('select'); select.setAttribute('aria-label','Услуга');
      services.forEach(s=>select.add(new Option(s.name+' · '+s.price+' ₽',s.id)));
      const date=node('input'); date.type='datetime-local'; date.title='Время гостиницы (Москва)'; date.setAttribute('aria-label','Дата услуги');
      const quantity = node('input');
      quantity.type = 'number';
      quantity.min = '1';
      quantity.max = '100';
      quantity.required = true;
      quantity.value = '1';
      quantity.setAttribute('aria-label','Количество');
      row.append(select,date,quantity,button('Заказать услугу',async()=>{
        if (!quantity.checkValidity()) throw new Error(errors.INVALID_QUANTITY);
        await api(path+'/services','POST',{serviceId:select.value,serviceDate:date.value,quantity:Number(quantity.value)}); await refresh();
      }));
      if (prepareServiceDate(date, booking)) card.append(row);
      else card.append(node('p','Время заказа услуг истекло.'));
    }
    if(booking.status==='Created') card.append(button('Отменить бронь',async()=>{
      await api(path+'/cancel','POST'); await refresh(); get('rooms').replaceChildren();
    }));
    mine.append(card);
  }
  if(!bookings.length) mine.append(node('p','Бронирований пока нет.'));
}
const register=get('register'), book=get('book');
register.onsubmit=handle(register.querySelector('button'),async()=>{
  await api('/guest-api/register','POST',{name:register.elements.name.value}); await refresh();
});
book.onsubmit=handle(book.querySelector('button'),search);
book.oninput=()=>{ ++searchId; get('rooms').replaceChildren(); };
try {
  [rooms,services]=await Promise.all([api('/api/rooms'),api('/api/services')]);
  await refresh();
} catch(error) { get('message').textContent=error.message; }
