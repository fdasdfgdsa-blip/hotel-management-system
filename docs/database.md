# База данных PostgreSQL 18

[Схема SQL](../src/HotelManagement.Api/Database/schema.sql) · [Реализация хранилища](../src/HotelManagement.Api/HotelStore.cs) · [Резервная копия](deployment.md)

При старте `HotelStore.Initialize` открывает транзакцию и берёт транзакционную блокировку `pg_advisory_xact_lock(72689231)`. Затем читает встроенный ресурс `Database/schema.sql`, применяет изменения и добавляет начальные записи. Повторный запуск сохраняет прежние данные. В Docker файлы БД хранятся в томе `hotel_postgres`, ключи прежних cookie и сертификат режима LAN — отдельно в `hotel_keys`.

## Связи таблиц

```mermaid
erDiagram
    rooms ||--o| blocked_rooms : "закрытие"
    rooms ||--o{ bookings : "история"
    guests ||--o| guest_accounts : "аккаунт"
    guest_accounts ||--o{ guest_sessions : "сеансы"
    guests ||--o{ bookings : "владелец"
    rooms ||--o{ reservations : "периоды"
    bookings ||--o| reservations : "активный резерв"
    bookings ||--o{ booking_history : "события"
    bookings ||--o{ booking_services : "позиции"
    services ||--o{ booking_services : "вид услуги"
```

Диаграмма показывает связи по внешним ключам. Справочник `categories` связан с `rooms.category` по текстовому названию. Приложение проверяет его при записи. Внешнего ключа на категорию нет.

| Таблица | Поля и назначение |
|---|---|
| `rooms` | `id` — UUID, `number` — уникальное обозначение, `category`, `floor`, `price`, `capacity`, `archived`, `revision` |
| `categories` | `name` — первичный ключ. При переименовании обновляются карточки и их версии |
| `blocked_rooms` | Наличие строки с ключом `room_id` запрещает создание брони и заселение |
| `guest_accounts` | `guest_id` ссылается на гостя. Адрес `email` приводится к нижнему регистру и уникален. В `password_hash` записан результат ASP.NET Core PasswordHasher |
| `guest_sessions` | `token_hash` содержит SHA-256 случайного токена, `guest_id` связан с учётной записью, `expires_at` ограничивает доступ 12 часами. При входе удаляются истёкшие записи |
| `guests` | `id` — UUID, `name` — имя до 120 символов. Совпадения имён допустимы |
| `bookings` | `id`, `guest_id`, `room_id`, `room_number`, `arrival`, `departure`, `total`, `comment`, `status`, `created_at`, `updated_at`, `arrived_at`, `departed_at` |
| `reservations` | `booking_id` — первичный ключ, `room_id`, `arrival`, `departure`. Только действующие резервы |
| `booking_history` | `booking_id`, `status`, `changed_at`. Событие создания и последующие переходы |
| `services` | `id`, уникальное `name`, текущая цена `price` |
| `booking_services` | `id` позиции, `booking_id`, `service_id`, `quantity`, `service_date`, `price` на момент заказа |

## Запись и конкурентный доступ

- Уровень изоляции — Read Committed. При резервировании используется блокировка строки номера `FOR UPDATE`. Под блокировкой проверяются существующие резервы и версия карточки. Индекс `ix_reservations_room_period` ускоряет поиск пересечений. Сам индекс не запрещает пересечения.
- Сначала создаётся резерв, затем бронь и событие `Created`. Внешний ключ `reservations.booking_id` проверяется при фиксации транзакции. При отказе резерв отдельно не сохраняется.
- Смена статуса блокирует бронь и номер. Отмена или выезд удаляют резерв и сохраняют историю. Индексы `occupied_rooms` и `history_booking` помогают проверять занятость и читать события.
- Версия `rooms.revision` начинается с 1 и возрастает после правки карточки и переименования её категории. Обозначение записывается в `bookings.room_number`. При обновлении пустое поле заполняется номером на момент миграции. Ранее изменённое обозначение таким способом восстановить нельзя.
- Изменение услуг блокирует бронь. Индекс `one_service_per_day` уникален по брони, услуге и календарному дню. Первоначальное ограничение на пару идентификаторов снимается в том же SQL-скрипте.

## Время и суммы

`arrival` и `departure` имеют тип DATE. Фактические события используют timestamptz, а `service_date` — местное время гостиницы без смещения. Для сравнения с заказом время выезда переводится в Europe/Moscow. Старые записи могут не содержать фактических времён.

Стоимость проживания фиксируется в `bookings.total`. Цена позиции сохраняется отдельно от текущей цены справочника. Представление `billable_services` исключает отменённые брони и позиции после фактического выезда. При отсутствии времени выезда ограничение по нему не применяется. Исходные позиции при смене статуса остаются в таблице. При явной отмене отдельной услуги её строка удаляется.

Ограничения CHECK проверяют положительную цену и вместимость, длину имени и комментария, порядок дат, статусы и количество от 1 до 100. Правила с `NOT VALID` проверяют новые записи и изменения, сохраняя прежние строки без принудительного пересчёта. Дополнительные пределы тарифа, этажа и вместимости проверяет [Management.cs](../src/HotelManagement.Api/Management.cs).

## Сверка стоимости

Запрос можно выполнить в pgAdmin. Он только читает данные. Сумма отменённой брони справочная.

```sql
SELECT b.id, b.room_number, b.status, b.total AS stay,
       COALESCE(SUM(s.price * s.quantity), 0) AS services,
       b.total + COALESCE(SUM(s.price * s.quantity), 0) AS grand_total
FROM bookings AS b
LEFT JOIN billable_services AS s ON s.booking_id = b.id
GROUP BY b.id
ORDER BY b.created_at DESC;
```

## Возврат номера из архива

При архивации и восстановлении меняются archived и revision одной строки rooms. Ключ номера, предыдущие бронирования и строка blocked_rooms сохраняются. После восстановления сайт проверяет актуальность версии перед новой бронью.


## Проверка после запуска

Ожидаются 11 пользовательских таблиц и представление billable_services. Для проверки без чтения персональных данных выполните команду в каталоге Compose.

```powershell
docker compose exec -T db psql -U hotel -d hotel_management -c "SELECT tablename FROM pg_tables WHERE schemaname='public' ORDER BY tablename"
```

Сеанс связан с аккаунтом по guest_id. Закрытие сеанса оставляет карточку, пароль и историю броней на месте. При новом входе используется новый случайный токен. Утрата прежнего cookie до привязки старой карточки препятствует самостоятельному переносу этой карточки.
