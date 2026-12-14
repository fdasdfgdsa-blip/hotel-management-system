# HTTP API v1.3.0

[Структура модулей](modules.md) · [Резервирование](protocol-room-reservation.md) · [Услуги](protocol-service-booking.md)

Базовый адрес Docker — `http://127.0.0.1:5282`. Для профиля Hotel Local используйте порт 5283. Передавайте тела запросов с `Content-Type: application/json`. Идентификаторы `{id}` и `{item}` имеют формат UUID. Денежные значения указаны в рублях. Плановые даты имеют вид `yyyy-MM-dd`, время услуги — `yyyy-MM-ddTHH:mm:ss` по Москве без смещения.

## Каталог без входа

| Метод | Путь | Результат |
|---|---|---|
| GET | `/api/rooms` | 200, массив RoomDto без архивных номеров |
| GET | `/api/rooms/{id}` | 200, номер, либо 404 |
| GET | `/api/rooms/{id}/availability` | 200, `{"available":true}` или false. Обязательны параметры `checkInDate` и `checkOutDate` |
| GET | `/api/services` | 200, массив услуг с полями `id`, `name`, `price` |

В RoomDto входят `id`, `number`, `categoryName`, `floor`, `pricePerNight`, `capacity`, `isAvailable` и `revision`. Поле `isAvailable` относится к сегодняшнему дню. Для периода используйте отдельный запрос. Пример чтения без записи в базу в PowerShell на компьютере с московским временем:

```powershell
$base = 'http://127.0.0.1:5282'
$rooms = Invoke-RestMethod "$base/api/rooms"
$room = $rooms | Select-Object -First 1
$arrival = (Get-Date).ToString('yyyy-MM-dd')
$departure = (Get-Date).AddDays(2).ToString('yyyy-MM-dd')
Invoke-RestMethod "$base/api/rooms/$($room.id)/availability?checkInDate=$arrival&checkOutDate=$departure"
```

## Гостевой кабинет

В [HotelAccess.cs](../src/HotelManagement.Api/HotelAccess.cs) cookie `hotel-guest` содержит случайный токен сеанса. Путь `/guest-api`, HttpOnly, SameSite Strict, Secure при HTTPS. Сервер проверяет срок действия в PostgreSQL. Вход и регистрация вместе ограничены 20 запросами за минуту на IP, затем возвращается 429.

| Метод | Путь | Вход и успешный результат |
|---|---|---|
| POST | `/guest-api/register` | `{"name":"Анна","email":"anna@example.org","password":"demo-only-14"}`. 200 и карточка, 400 при ошибке ввода, 409 при конфликте. Для привязки вместо имени передайте `legacyId` из `legacy.id` и прежний cookie |
| POST | `/guest-api/login` | Поля `email`, `password`. 200 и карточка с новым сеансом, 401 при ошибке |
| POST | `/guest-api/logout-all` | Завершение всех сеансов данного гостя. 200, без входа 401 |
| POST | `/guest-api/logout` | Без тела. 200, удаляет текущий сеанс и cookie |
| GET | `/guest-api/me` | 200, `guest` для авторизованного гостя, `legacy` для привязки прежней карточки. Отсутствующие значения равны null. adminAvailable указывает, доступен ли вход администратора с этого порта |
| GET | `/guest-api/bookings` | 200, только свои брони. Комментарий скрыт |
| POST | `/guest-api/bookings` | Номер, версия и даты. 201 и BookingDto |
| POST | `/guest-api/bookings/{id}/cancel` | Без тела. 200 и отменённая бронь |
| GET | `/guest-api/bookings/{id}/services` | 200, учитываемые позиции своей брони |
| POST | `/guest-api/bookings/{id}/services` | Заказ услуги, 200 и BookedServiceDto |
| PUT | `/guest-api/bookings/{id}/services/{item}` | `{"quantity":2}`, 200 |
| DELETE | `/guest-api/bookings/{id}/services/{item}` | Отмена позиции, 200 |

Без действующей сессии список и создание брони возвращают 401. Для операций над чужой бронью сервер возвращает 404. При переданном заголовке Origin изменяющие запросы должны исходить с адреса этого приложения.

### Повторный вход и выход

1. Создайте учётную запись в одном браузере и оформите бронь. В отдельном профиле обратитесь к `GET /guest-api/bookings` до входа. Ожидается 401.
2. Во втором профиле отправьте почту и пароль на `POST /guest-api/login`. Браузер принимает cookie. Теперь список броней содержит ту же запись, что в первом профиле.
3. Обычный выход удаляет один сеанс. После `POST /guest-api/logout-all` новый запрос списка броней из любого прежнего сеанса получает 401.

## Администратор

На гостевом сетевом порту 8443 раздел `/admin/` и служебные операции возвращают 403. На основном адресе при отсутствии или ошибке HTTP Basic сервер запрашивает учётные данные с ответом 401. Каталог номеров и услуг доступен для чтения без входа.

Все следующие операции требуют HTTP Basic с именем `admin` и настроенным паролем. Названия маршрутов и коды ответа определены в [Program.cs](../src/HotelManagement.Api/Program.cs), [HotelEndpoints.cs](../src/HotelManagement.Api/HotelEndpoints.cs) и [Management.cs](../src/HotelManagement.Api/Management.cs).

### Гости, брони и проживание

| Метод | Путь | Вход и успешный результат |
|---|---|---|
| GET | `/api/guests` | 200, список гостей |
| GET | `/api/guests/{id}` | 200, карточка |
| POST | `/api/guests` | `{"name":"Анна Петрова"}`, 201 и Location |
| PUT | `/api/guests/{id}` | Новое непустое имя до 120 символов, 204 |
| GET | `/api/bookings` | 200, список. Можно передать `?guestId={uuid}` |
| GET | `/api/bookings/{id}` | 200, BookingDto |
| POST | `/api/bookings` | 201, BookingDto и Location |
| GET | `/api/bookings/{id}/history` | 200, события `status` и `at` в порядке времени |
| POST | `/api/bookings/{id}/cancel` | Created → Cancelled, 200 |
| POST | `/api/bookings/{id}/check-in` | Created → CheckedIn, 200 |
| POST | `/api/bookings/{id}/check-out` | CheckedIn → CheckedOut, 200 |
| GET | `/api/bookings/{id}/services` | 200, список учитываемых позиций |
| POST | `/api/bookings/{id}/services` | 201, BookedServiceDto и Location |
| PUT | `/api/bookings/{id}/services/{item}` | `{"quantity":2}`, 200 |
| DELETE | `/api/bookings/{id}/services/{item}` | 200, удаление отдельной позиции |

При смене статуса тело запроса не требуется. В ответе приходит обновлённая бронь. Интерфейс администратора выполняет поиск по имени, номеру, статусу и периоду на клиенте.

### Номера и категории

| Метод | Путь | Вход и успешный результат |
|---|---|---|
| GET | `/api/manage/rooms` | 200, все номера, включая архивные. Поля `id`, `number`, `occupied`, `blocked`, `archived`, `category`, `floor`, `capacity`, `pricePerNight` |
| POST | `/api/manage/rooms` | Карточка номера, 200 и `id` |
| PUT | `/api/manage/rooms/{id}` | Полная карточка и `revision`, 200 и `id` |
| POST | `/api/manage/rooms/{id}/restore` | 204 при восстановлении, 404 для неизвестного или уже активного номера. Блокировка сохраняется |
| DELETE | `/api/manage/rooms/{id}` | Архивирование без удаления истории, 204 |
| PUT | `/api/rooms/{id}/availability` | `{"available":false}` закрывает, true открывает. 204 |
| GET | `/api/manage/categories` | 200, массив названий |
| POST | `/api/manage/categories` | `{"name":"Комфорт"}`, 204 |
| PUT | `/api/manage/categories?current=Комфорт` | `{"name":"Комфорт плюс"}`, 204. Исходное имя кодируется в URL |

Обозначение номера — до 20 символов, категория — из существующего справочника, название до 80 символов. Этаж 1–200, вместимость 1–100, тариф 0,01–10 000 000 ₽ с точностью до копейки. Пример создания:

```json
{
  "number": "305",
  "categoryName": "Люкс",
  "floor": 3,
  "capacity": 2,
  "pricePerNight": 7200
}
```

Для правки получите актуальную `revision` через `GET /api/rooms/{id}` и добавьте её к телу. Версия увеличивается и при переименовании категории. При конфликте перечитайте карточку и сверьте изменения перед повторной записью.

## Данные брони и услуг

Пример тела гостевого запроса на создание брони. Подставьте будущий свободный период и версию из каталога. Для администратора добавьте `guestId` существующей карточки и при необходимости `comment` до 500 символов.

```json
{
  "roomId": "11111111-1111-1111-1111-111111111101",
  "roomRevision": 1,
  "checkInDate": "2030-05-10",
  "checkOutDate": "2030-05-12"
}
```

Оба кабинета передают `roomRevision`. Если поле пропущено, сервер для совместимости использует текущий тариф. В запросе цена не задаётся.

| Поля BookingDto | Значение |
|---|---|
| `id`, `guestId`, `roomId`, `roomNumber` | Идентификаторы и обозначение номера, сохранённое в брони |
| `checkInDate`, `checkOutDate`, `status`, `comment` | Период, состояние и служебный комментарий |
| `createdAt`, `updatedAt`, `arrivedAt`, `departedAt` | Временные отметки, отсутствующие события могут иметь null |
| `totalPrice`, `servicesTotal`, `grandTotal` | Проживание, услуги и их сумма. При отмене итог справочный |

Заказ принимает `serviceId`, `quantity` и `serviceDate`. Позиция BookedServiceDto содержит `id`, `bookingId`, `serviceId`, `name`, `price`, `quantity`, `serviceDate` и `status`. Для PUT и DELETE в `{item}` передавайте `id` позиции. Обе операции при успехе возвращают `{"success":true}`. [Пример заказа и расчёт](protocol-service-booking.md).

## Ошибки

Типичный ответ — `{"errorCode":"ROOM_NOT_AVAILABLE"}`. Часть отказов, включая некоторые ошибки управления каталогом и проверки доступа, не содержит JSON. Сначала проверяйте HTTP-статус.

| HTTP | Причина |
|---|---|
| 400 | `INVALID_REQUEST`, `INVALID_BOOKING_PERIOD`, `INVALID_QUANTITY`, `INVALID_SERVICE_DATE` или неверные поля карточки |
| 401 / 403 | Отсутствуют действующие учётные данные или отклонён Origin |
| 404 | `ROOM_NOT_FOUND`, `GUEST_NOT_FOUND`, `BOOKING_NOT_FOUND`, `SERVICE_NOT_FOUND` либо недоступный ресурс |
| 409 | `ROOM_NOT_AVAILABLE`, `ROOM_BLOCKED`, `INVALID_BOOKING_STATUS`, `SERVICE_ALREADY_ADDED` |
| 409 | `DUPLICATE_CATEGORY`, `DUPLICATE_ROOM`, `ACTIVE_BOOKING` при архивации, `ACTIVE_NUMBER` при перенумерации |
| 409 | `STALE_ROOM` при несовпадении версии или правке номера без неё |
| 415 | Неподдерживаемый тип содержимого запроса |
| 500 | `INTERNAL_ERROR` при необработанной ошибке. Проверить журналы сервера |
