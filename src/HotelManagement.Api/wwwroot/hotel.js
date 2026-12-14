import { totals, serviceLine, hotelTime, prepareServiceDate } from '/charges.js';
const byId = id => document.getElementById(id);
const sections = ['rooms', 'bookings', 'guests', 'services'];
const money = new Intl.NumberFormat('ru-RU', { style: 'currency', currency: 'RUB', maximumFractionDigits: 2 });
const day = new Intl.DateTimeFormat('ru-RU', { day: 'numeric', month: 'short', year: 'numeric', timeZone: 'UTC' });
const statuses = { Created: 'Забронирован', CheckedIn: 'Гость заселён', CheckedOut: 'Гость выселен', Cancelled: 'Отменён' };
const errors = {
  STALE_ROOM: 'Карточка изменилась. Снова нажмите «Изменить» и проверьте данные.',
  DUPLICATE_CATEGORY: 'Категория с таким названием уже существует.',
  DUPLICATE_ROOM: 'Такой номер уже есть в каталоге или архиве.',
  ACTIVE_NUMBER: 'Номер нельзя переименовать до завершения активных броней.',
  ACTIVE_BOOKING: 'Для архива сначала завершите активные брони.',
  INVALID_REQUEST: 'Проверьте заполнение полей.',
  INVALID_BOOKING_PERIOD: 'Заезд с сегодняшнего дня, выезд позже заезда.',
  ROOM_BLOCKED: 'Номер закрыт. Перед заселением откройте его в разделе «Номера».',
  ROOM_NOT_FOUND: 'Номер не найден.',
  ROOM_NOT_AVAILABLE: 'Номер недоступен на эти даты.',
  INVALID_BOOKING_STATUS: 'Операция недоступна для текущего статуса бронирования.',
  INVALID_SERVICE_DATE: 'Выберите будущее время в пределах проживания.',
  INVALID_QUANTITY: 'Введите целое количество от 1 до 100.',
  SERVICE_ALREADY_ADDED: 'Эта услуга уже есть в бронировании.',
  SERVICE_NOT_FOUND: 'Услуга не найдена.'
};

const state = { rooms: [], guests: [], services: [], bookings: [], period: null, activeBooking: null };
const bookingForm = byId('booking-form');
const serviceDialog = byId('service-dialog');

async function api(path, method = 'GET', body) {
  const options = { method };
  if (body !== undefined) {
    options.headers = { 'Content-Type': 'application/json' };
    options.body = JSON.stringify(body);
  }
  const response = await fetch('/api' + path, options);
  if (!response.ok) {
    const error = await response.json().catch(() => ({}));
    throw new Error(errors[error.errorCode] ?? 'Запрос не выполнен. Проверьте подключение и повторите.');
  }
  return response.status === 204 ? undefined : response.json();
}

function notice(message = '', error = false, target = byId('notice')) {
  target.hidden = !message;
  target.textContent = message;
  target.toggleAttribute('data-error', error);
}

function element(tag, text, className) {
  const node = document.createElement(tag);
  if (text !== undefined) node.textContent = text;
  if (className) node.className = className;
  return node;
}

function action(text, handler, className = 'secondary') {
  const button = element('button', text, className);
  button.type = 'button';
  button.addEventListener('click', () => perform(button, handler));
  return button;
}

async function perform(button, operation, target) {
  button.disabled = true;
  notice('', false, target);
  try {
    await operation();
  } catch (error) {
    notice(error.message, true, target);
  } finally {
    button.disabled = false;
  }
}

function onSubmit(form, handler, target) {
  form.addEventListener('submit', event => {
    event.preventDefault();
    perform(event.submitter ?? form.querySelector('button'), () => handler(Object.fromEntries(new FormData(form))), target);
  });
}

function updateOptions(select, items, label, emptyText) {
  const selected = select.value;
  select.replaceChildren(new Option(emptyText, ''), ...items.map(item => new Option(label(item), item.id)));
  if (items.some(item => item.id === selected)) select.value = selected;
}

function guestName(guest) {
  return guest.name ?? 'Гость ' + guest.id.slice(0, 8);
}

function showPage() {
  const requested = location.hash.slice(1);
  const page = sections.includes(requested) ? requested : 'rooms';
  sections.forEach(id => { byId(id).hidden = id !== page; });
  document.querySelectorAll('nav a').forEach(link => {
    if (link.hash === '#' + page) link.setAttribute('aria-current', 'page');
    else link.removeAttribute('aria-current');
  });
}

function inputDate(offset) {
  return hotelTime(offset * 1440).slice(0, 10);
}

const roomForm = byId('room-form');
const categoryForm = byId('category-form');
roomForm.onreset = () => {
  delete roomForm.dataset.id;
  byId('save-room').textContent = 'Добавить номер';
};
function editRoom(room) {
  roomForm.dataset.id = room.id;
  roomForm.dataset.revision = room.revision;
  byId('catalog').open = true;
  for (const field of ['number','categoryName','floor','capacity','pricePerNight'])
    roomForm.elements[field].value = room[field];
  byId('save-room').textContent = 'Сохранить номер';
  roomForm.elements.number.focus();
}
onSubmit(roomForm, async data => {
  const id = roomForm.dataset.id;
  for (const key of ['floor','capacity','pricePerNight']) data[key] = Number(data[key]);
  if (id) data.revision = Number(roomForm.dataset.revision);
  try {
    await api('/manage/rooms' + (id ? '/' + id : ''), id ? 'PUT' : 'POST', data);
  } catch (error) {
    await refresh();
    throw error;
  }
  roomForm.reset();
  await refresh();
  notice('Номер сохранён.');
});
onSubmit(categoryForm, async data => {
  const suffix = data.current ? '?current=' + encodeURIComponent(data.current) : '';
  await api('/manage/categories' + suffix, data.current ? 'PUT' : 'POST', { name: data.name });
  categoryForm.reset();
  await refresh();
  notice('Категория сохранена.');
});

async function renderRooms() {
  const period = state.period;
  const rooms = state.rooms;
  const availability = period
    ? await Promise.all(rooms.map(async room => {
        try {
          return (await api('/rooms/' + room.id + '/availability?' + new URLSearchParams(period))).available;
        } catch (error) {
          if (error.message === errors.ROOM_NOT_FOUND) return null;
          throw error;
        }
      }))
    : state.rooms.map(room => room.isAvailable);
  if (period !== state.period || rooms !== state.rooms) return;
  const cards = state.rooms.map((room, index) => {
    const available = availability[index];
    if (available === null) return null;
    const card = element('article', undefined, 'card');
    const actions = element('div', undefined, 'actions');
    const reserve = action('Выбрать', () => {
      bookingForm.elements.roomId.value = room.id;
      const dates = byId('availability-form').elements;
      bookingForm.elements.checkInDate.value = dates.checkInDate.value;
      bookingForm.elements.checkOutDate.value = dates.checkOutDate.value;
      location.hash = 'bookings';
    }, '');
    const changeAvailability = (text, available) => action(text, async () => {
      await api('/rooms/' + room.id + '/availability', 'PUT', { available });
      await refresh();
      notice(available ? 'Закрытие номера снято.' : 'Номер закрыт для новых броней.');
    });
    const info = state.inventory.find(item => item.id === room.id) ?? {};
    const status = info.occupied ? 'Занят' : room.isAvailable ? 'Свободен' : 'Забронирован';
    reserve.disabled = !available;
    actions.append(action('Изменить', () => editRoom(room)), action('В архив', async () => {
      if (!confirm('Архивировать номер ' + room.number + '?')) return;
      await api('/manage/rooms/' + room.id, 'DELETE');
      roomForm.reset();
      await refresh();
      notice('Номер ' + room.number + ' перенесён в архив.');
    }));
    actions.append(reserve, changeAvailability('Закрыть', false), changeAvailability('Открыть', true));
    card.append(element('h2', 'Номер ' + room.number), element('p', room.categoryName),
      element('p', room.floor + ' этаж, мест: ' + room.capacity, 'muted'),
      element('p', money.format(room.pricePerNight) + ' за ночь'),
      element('p', (info.blocked ? (info.occupied ? 'Занят, закрыт для новых броней' : 'Закрыт') : status + ' сегодня') + (period ? (available ? ' · доступен на период' : ' · недоступен на период') : ''), 'muted'),
      actions);
    return card;
  });
  byId('room-list').replaceChildren(...cards.filter(Boolean));
  const archived = state.inventory.filter(item => item.archived);
  byId('archive-count').textContent = archived.length;
  byId('archive-list').replaceChildren(...archived.map(item => {
    const card = element('article', undefined, 'card');
    card.append(element('h3', 'Номер ' + item.number), element('p', item.category),
      element('p', item.floor + ' этаж, мест: ' + item.capacity + ', ' + money.format(item.pricePerNight) + ' за ночь'),
      element('p', item.blocked ? 'После восстановления останется закрытым' : 'После восстановления доступен для брони'),
      action('Восстановить', async () => {
        await api('/manage/rooms/' + item.id + '/restore', 'POST');
        await refresh();
        notice('Номер ' + item.number + ' восстановлен.' + (item.blocked ? ' Нажмите «Открыть» для продажи.' : ''));
      }));
    return card;
  }));
  if (!archived.length) byId('archive-list').append(element('p', 'Архив пуст.'));

}

const filters = byId('filters');
filters.onsubmit = event => event.preventDefault();
for (const [value, name] of Object.entries(statuses)) filters.elements.status.add(new Option(name,value));
filters.oninput = event => {
  if (event.target === filters.elements.query) delete filters.dataset.guest;
  renderBookings();
};
filters.onreset = () => {
  delete filters.dataset.guest;
  queueMicrotask(renderBookings);
};
function renderGuests() {
  const query = byId('guest-search').value.trim().toLowerCase();
  const items = state.guests.filter(g => guestName(g).toLowerCase().includes(query)).map(g => {
    const item = element('li', guestName(g) + ' · ' + g.id.slice(0,8) + ' ');
    item.append(action('Изменить имя', async () => {
      const name = prompt('Имя гостя', g.name || '');
      if (name === null) return;
      await api('/guests/' + g.id, 'PUT', { name });
      await refresh();
    }), action('История гостя', () => {
      filters.reset();
      filters.dataset.guest = g.id;
      filters.elements.query.value = guestName(g);
      renderBookings();
      location.hash = 'bookings';
    }));
    return item;
  });
  byId('guest-list').replaceChildren(...(items.length ? items : [element('li','Гостей не найдено')]));
}
byId('guest-search').oninput = renderGuests;
const stamp = value => value ? new Date(value).toLocaleString('ru-RU') : 'нет данных';
function renderBookings() {
  const list = byId('booking-list');
  const rooms = new Map(state.inventory.map(room => [room.id, room.number]));
  const guests = new Map(state.guests.map(guest => [guest.id, guestName(guest)]));
  if (filters.dataset.guest) filters.elements.query.value = guests.get(filters.dataset.guest) ?? '';
  const f = Object.fromEntries(new FormData(filters));
  if (f.from && f.to && f.from >= f.to) {
    const error = element('p', 'Конец периода должен быть позже начала.', 'form-error');
    error.setAttribute('role', 'alert');
    list.replaceChildren(error);
    return;
  }
  const cards = state.bookings.filter(b =>
    (filters.dataset.guest ? b.guestId === filters.dataset.guest :
      (guests.get(b.guestId) || '').toLowerCase().includes(f.query.trim().toLowerCase())) &&
    (!f.room || b.roomId === f.room) && (!f.status || b.status === f.status) &&
    (!f.from || b.checkOutDate > f.from) && (!f.to || b.checkInDate < f.to)
  ).map(booking => {
    const path = '/bookings/' + booking.id;
    const card = element('article', undefined, 'card');
    const actions = element('div', undefined, 'actions');
    card.append(element('h3', (guests.get(booking.guestId) ?? 'Гость') + ' — номер ' + (booking.roomNumber ?? rooms.get(booking.roomId) ?? '')),
      element('p', day.format(new Date(booking.checkInDate)) + ' — ' + day.format(new Date(booking.checkOutDate))),
      element('p', (statuses[booking.status] ?? booking.status) + ' · ' + totals(booking), 'muted'));
    const transition = (label, route, message) => action(label, async () => {
      await api(path + '/' + route, 'POST');
      await refresh();
      notice(message);
    });
    if (booking.status === 'Created') {
      const blocked = state.inventory.find(room => room.id === booking.roomId)?.blocked;
      actions.append(blocked ? element('p',errors.ROOM_BLOCKED) : transition('Заселить', 'check-in', 'Гость заселён.'),
        transition('Отменить бронь', 'cancel', 'Бронирование отменено.'));
    }
    if (booking.status === 'CheckedIn') actions.append(transition('Выселить', 'check-out', 'Гость выселен.'));
    actions.append(action('Услуги', () => openServices(booking)));
    const details = element('details');
    const history = element('ol');
    details.append(element('summary','Подробности и история'),
      element('p','Бронь ' + booking.id),
      element('p','Комментарий: ' + (booking.comment || '—')),
      element('p','Создана: ' + stamp(booking.createdAt) + ' · Изменена: ' + stamp(booking.updatedAt)),
      element('p','Фактический заезд: ' + stamp(booking.arrivedAt) + ' · Выезд: ' + stamp(booking.departedAt)),history);
    details.ontoggle = async () => {
      if (!details.open) return;
      try {
        const events = await api(path + '/history');
        history.replaceChildren(...events.map(e => element('li',stamp(e.at) + ' · ' + statuses[e.status])));
        if (!events.length) history.textContent = 'История до обновления недоступна';
      } catch (error) { notice(error.message,true); }
    };
    card.append(details,actions);
    return card;
  });
  list.replaceChildren(...(cards.length ? cards : [element('p', 'Бронирований пока нет.', 'muted')]));
}

async function renderOrderedServices(booking) {
  const ordered = await api('/bookings/' + booking.id + '/services');
  const rows = ordered.map(service => serviceLine(service, booking, '/bookings/' + booking.id + '/services',
    api, async () => { await refresh(); await renderOrderedServices(booking); },
    message => notice(message,true,byId('service-form').querySelector('.form-error'))));
  byId('ordered-services').replaceChildren(...(rows.length ? rows : [element('li', 'Услуги ещё не добавлены.')]));
}

async function openServices(booking) {
  state.activeBooking = booking;
  const form = byId('service-form');
  form.reset();
  const active = ['Created', 'CheckedIn'].includes(booking.status) &&
    prepareServiceDate(form.elements.serviceDate, booking);
  for (const field of form.querySelectorAll('label, button[type="submit"], button:not([type])')) field.hidden = !active;
  form.elements.serviceDate.title = 'Время гостиницы (Москва)';
  notice('', false, form.querySelector('.form-error'));
  await renderOrderedServices(booking);
  serviceDialog.showModal();
}

async function refresh() {
  const categories = await api('/manage/categories');
  const choices = categories.map(name => ({ id: name, name }));
  updateOptions(categoryForm.elements.current, choices, item => item.name, 'Новая категория');
  updateOptions(roomForm.elements.categoryName, choices, item => item.name, 'Выберите категорию');
  state.inventory = await api('/manage/rooms');
  [state.rooms, state.guests, state.services, state.bookings] =
    await Promise.all(['/rooms', '/guests', '/services', '/bookings'].map(path => api(path)));
  updateOptions(bookingForm.elements.guestId, state.guests, guest => guestName(guest) + ' · ' + guest.id.slice(0,8), 'Выберите гостя');
  updateOptions(bookingForm.elements.roomId, state.rooms, room => room.number + ' — ' + room.categoryName + ' · ' + room.pricePerNight + ' ₽/ночь', 'Выберите номер');
  updateOptions(byId('service-form').elements.serviceId, state.services, service => service.name, 'Выберите услугу');
  updateOptions(filters.elements.room, state.inventory, item => item.number, 'Все номера');
  renderGuests();
  byId('service-list').replaceChildren(...state.services.map(service => {
    const card = element('article', undefined, 'card');
    card.append(element('h2', service.name), element('p', money.format(service.price) + ' за единицу'));
    return card;
  }));
  renderBookings();
  if (state.period && state.period.checkInDate < inputDate(0)) state.period = null;
  await renderRooms();
}

for (const form of [bookingForm, byId('availability-form')]) {
  form.elements.checkInDate.value = inputDate(0);
  form.elements.checkOutDate.value = inputDate(2);
}
byId('availability-form').oninput = () => {
  state.period = null;
  renderRooms();
  notice('Даты изменены. Проверьте доступность заново.');
};
onSubmit(byId('availability-form'), async data => {
  if (data.checkInDate < inputDate(0) || data.checkOutDate <= data.checkInDate)
    throw new Error(errors.INVALID_BOOKING_PERIOD);
  state.period = data;
  try {
    await refresh();
  } catch (error) {
    if (state.period === data) state.period = null;
    throw error;
  }
});
onSubmit(byId('guest-form'), async data => {
  const guest = await api('/guests', 'POST', data);
  byId('guest-form').reset();
  await refresh();
  bookingForm.elements.guestId.value = guest.id;
  notice('Гость зарегистрирован.');
});
onSubmit(bookingForm, async data => {
  data.roomRevision = state.rooms.find(room => room.id === data.roomId)?.revision;
  try {
    await api('/bookings', 'POST', data);
  } catch (error) {
    await refresh();
    if (error.message === errors.STALE_ROOM) throw new Error('Номер изменился. Проверьте обновлённый тариф перед повторной бронью.');
    throw error;
  }
  bookingForm.elements.comment.value = '';
  await refresh();
  notice('Бронирование создано.');
});
onSubmit(byId('service-form'), async data => {
  data.quantity = Number(data.quantity);
  await api('/bookings/' + state.activeBooking.id + '/services', 'POST', data);
  await refresh();
  await renderOrderedServices(state.activeBooking);
}, byId('service-form').querySelector('.form-error'));
byId('close-service').addEventListener('click', () => serviceDialog.close());
window.addEventListener('hashchange', showPage);
showPage();
refresh().catch(error => notice(error.message, true));
