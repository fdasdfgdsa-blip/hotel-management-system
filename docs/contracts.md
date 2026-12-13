# 10. Описание API

Клиентское приложение взаимодействует с системой через HTTP API.

Основные точки входа.

| Метод | Адрес | Назначение | Состояние |
|-------|-------|-----------|-----------|
| GET | /api/rooms | Получение списка номеров | Реализовано |
| GET | /api/rooms/{id} | Получение номера | Реализовано |
| POST | /api/bookings | Создание бронирования | Реализовано |
| GET | /api/bookings/{id} | Получение бронирования | Реализовано |
| POST | /api/bookings/{id}/cancel | Отмена бронирования | Реализовано |
| POST | /api/bookings/{id}/check-in | Заселение гостя | Реализовано |
| POST | /api/bookings/{id}/check-out | Выселение гостя | Реализовано |
| POST | /api/bookings/{id}/services | Добавление услуги | Реализовано |
| GET | /api/guests/{id} | Получение данных гостя | Реализовано |
| GET | /api/services | Список дополнительных услуг | Реализовано |
| GET | /api/rooms/{id}/availability | Проверка номера по query-параметрам `checkInDate` и `checkOutDate` | Реализовано |
| PUT | /api/rooms/{id}/availability | Закрытие или открытие номера, тело `{"available":false}` | Реализовано |
| GET | /api/bookings | История, необязательный фильтр `guestId` | Реализовано |
| GET | /api/guests | Список зарегистрированных гостей | Реализовано |
| POST | /api/guests | Регистрация гостя, тело `{"name":"Имя гостя"}` | Реализовано |
| GET | /api/bookings/{id}/services | Заказанные по данной брони услуги | Реализовано |

## Ответы реализованных точек входа

| Точка входа | Статус | Тело |
|---|---|---|
| `GET /api/rooms` | `200` | список `RoomDto` |
| `POST /api/bookings` | `201` | `BookingDto`, заголовок `Location` |
| | `400` | `{ "errorCode": "INVALID_REQUEST" }` или `{ "errorCode": "INVALID_BOOKING_PERIOD" }` |
| | `404` | `{ "errorCode": "ROOM_NOT_FOUND" }` |
| | `409` | `{ "errorCode": "ROOM_NOT_AVAILABLE" }` |
| | `415` | без тела — заголовок `Content-Type` не `application/json` |
| `GET /api/bookings/{id}` | `200` | `BookingDto` |
| | `404` | `{ "errorCode": "BOOKING_NOT_FOUND" }`; если `id` не является GUID — без тела |
| Любая | `500` | `{ "errorCode": "INTERNAL_ERROR" }` |

При отмене выполняется переход `Created → Cancelled`, при заселении
`Created → CheckedIn`, при выселении `CheckedIn → CheckedOut`.
Успешная операция возвращает `200` и обновлённый `BookingDto`.
Недопустимый переход возвращает `409 INVALID_BOOKING_STATUS`.
Отмена и выселение освобождают номер на оставшийся зарезервированный период.

При проверке доступности API возвращает `200` и объект с полем `available`.
Неверный период даёт `400 INVALID_BOOKING_PERIOD`. Изменение доступности
возвращает `204`, неизвестный номер даёт `404 ROOM_NOT_FOUND`.
Регистрация гостя возвращает `201` и ссылку на карточку, неизвестный гость
даёт `404 GUEST_NOT_FOUND`. Контракт заказа услуги описан в
[протоколе добавления услуги](protocol-service-booking.md).


---

# Контракты модулей в коде

Контракты взаимодействия модулей находятся в проекте
`src/HotelManagement.Contracts`. Модули ссылаются только на этот проект
и не обращаются к классам друг друга напрямую.

| Контракт | Получатель | Назначение |
|----------|-----------|-----------|
| `IRoomReservationService` | RoomModule | Резервирование номера на период (протокол № 1) |
| `IRoomCatalogService` | RoomModule | Получение данных о номерах, в том числе цены за ночь |

DTO: `RoomDto`, `ReserveRoomRequest`, `ReserveRoomResult`,
`CreateBookingRequest`, `BookingDto`, `CreateBookingResult`.

Коды ошибок резервирования вынесены в `RoomErrorCodes`:
`ROOM_NOT_FOUND`, `ROOM_NOT_AVAILABLE`, `INVALID_BOOKING_PERIOD`.

Код `INVALID_REQUEST` (`BookingErrorCodes`) возвращается, если в запросе
на бронирование не заполнены обязательные поля (`guestId`, `roomId`,
`checkInDate`, `checkOutDate`) или тело запроса не удалось прочитать,
например дата передана не в формате `yyyy-MM-dd`.

Код `BOOKING_NOT_FOUND` (`BookingErrorCodes`) возвращается, если
бронирование с указанным идентификатором не найдено.

При непредвиденной ошибке сервера возвращается код `INTERNAL_ERROR`
(`ApiErrorCodes`).

`BookingModule` использует оба контракта: сначала получает номер
через `IRoomCatalogService` (для расчёта стоимости), затем
резервирует его через `IRoomReservationService`.

## Гостевой API

Публичное чтение номеров и каталога услуг доступно через GET /api/rooms и GET /api/services. Остальные маршруты /api требуют HTTP Basic. POST /guest-api/register создаёт гостевой кабинет, GET /guest-api/me возвращает текущего гостя. GET и POST /guest-api/bookings читают и создают собственные брони. POST /guest-api/bookings/{id}/cancel отменяет бронь. GET и POST /guest-api/bookings/{id}/services работают с услугами своей брони. Идентификатор гостя сервер извлекает из защищённого cookie.

## Расширение v1.1.0

| Метод и путь | Данные |
|---|---|
| GET /api/manage/rooms | Состояния occupied, blocked, archived, UUID и номер |
| POST /api/manage/rooms, PUT /api/manage/rooms/{id} | number (до 20 знаков), categoryName из каталога, floor 1–200, capacity 1–100, pricePerNight от 0,01 до 10 млн с точностью до копейки. Ответ 200 с id. |
| DELETE /api/manage/rooms/{id} | Архивирование, 204 или 409 при наличии резерва |
| GET, POST /api/manage/categories | Список, создание с полем name до 80 знаков |
| PUT /api/manage/categories?current=Люкс | Переименование, тело {"name":"Люкс плюс"} |
| PUT /api/guests/{id} | Исправление имени, поле name до 120 знаков |
| GET /api/bookings/{id}/history | События status и at по времени |
| PUT, DELETE /api/bookings/{id}/services/{item} | Количество или отмена. Те же действия у владельца с префиксом /guest-api. |

К операциям управления нужен Basic. Бронь с неизвестным гостем получает 404 GUEST_NOT_FOUND. В ответе брони totalPrice — проживание, servicesTotal — услуги, grandTotal — итог. createdAt, updatedAt, arrivedAt, departedAt могут быть пустыми. Поле comment доступно администратору. [Правила проживания](protocol-room-reservation.md).

## Итоги в v1.1.1

Для обоих кабинетов GET списка услуг возвращает позиции, входящие в servicesTotal. При Cancelled это пустой список и нулевая стоимость услуг. При CheckedOut исключены позиции позже departedAt. Поле grandTotal всегда равно totalPrice + servicesTotal. При отмене это справочная сумма, а не требование оплаты. Изменять услуги закрытой брони нельзя (409).

## Изменения 1.1.2

GET /api/rooms и GET /api/rooms/{id} возвращают целое поле revision. При PUT /api/manage/rooms/{id} передайте revision из полученной карточки. При несовпадении или отсутствии версии сервер вернёт 409 STALE_ROOM. Снова прочитайте номер и предложите пользователю сверить изменения. При активной брони смена обозначения даёт 409 ACTIVE_NUMBER. Смена регистра собственной категории разрешена, совпадение с другой категорией даёт 409 DUPLICATE_CATEGORY.

POST /api/bookings и POST /guest-api/bookings принимают roomRevision. Оба кабинета передают версию показанного номера. Расхождение даёт 409 STALE_ROOM без создания брони. Для совместимости запрос без roomRevision оформляется по текущему тарифу. В ответе roomNumber содержит обозначение на момент бронирования. Заселение в закрытый номер даёт 409 ROOM_BLOCKED.

Для добавления и изменения услуги количество должно быть целым от 1 до 100. Выход за пределы даёт 400 INVALID_QUANTITY. Некорректный формат JSON или дробное значение дают 400 INVALID_REQUEST.
