# Модули и исходные файлы

[Решение HotelManagement.sln](../HotelManagement.sln) объединяет шесть проектов приложения и два проекта тестов. Запускаемым проектом служит **HotelManagement.Api**. Остальные проекты приложения — библиотеки.

## Разделение ответственности

| Проект в src | Главные классы и контракты | Ответственность |
|---|---|---|
| [Contracts](../src/HotelManagement.Contracts) | `RoomDto`, `BookingDto`, `CreateBookingRequest`, `ReserveRoomRequest`, `GuestDto`, `AddServiceRequest`, `BookedServiceDto` | Общие типы запросов, результатов, интерфейсы и коды ошибок |
| [Rooms](../src/HotelManagement.Rooms) | `RoomCatalogService`, `RoomReservationService`, `IRoomStore` | Выдача номеров и тарифов, доступность на сегодня, резервирование периода |
| [Booking](../src/HotelManagement.Booking) | `BookingService`, `HotelBooking`, `IBookingStore`, `BookingStatuses` | Проверка полей, подсчёт ночей, вызов резервирования, чтение и запись брони |
| [Guests](../src/HotelManagement.Guests) | `GuestService` и контракт `IGuestStore` | Регистрация, поиск по идентификатору, получение списка гостей |
| [Services](../src/HotelManagement.Services) | `BookingServiceCatalog` и контракт `IBookingServiceStore` | Чтение справочника и заказов, проверка количества и даты перед передачей в хранилище |
| [Api](../src/HotelManagement.Api) | `Program`, `HotelAccess`, `HotelEndpoints`, `Management`, `HotelStore` | Запуск, доступ, маршруты, операции с PostgreSQL и выдача страниц |

Api ссылается на Rooms, Booking, Guests и Services. Каждый из этих четырёх проектов ссылается на Contracts. В частности, Booking запрашивает данные и резерв через `IRoomCatalogService` и `IRoomReservationService`. Реализации подбираются при запуске. DTO — объект с полями, которые передаются между частями приложения.

## Где искать реализацию в Api

| Файл | Что открыть |
|---|---|
| [Program.cs](../src/HotelManagement.Api/Program.cs) | Регистрация зависимостей, инициализация, обработчик исключений, общий каталог и создание брони администратором |
| [GuestAccounts.cs](../src/HotelManagement.Api/GuestAccounts.cs) | Работа с учётными записями, создание и прекращение сеансов |
| [LanAccess.cs](../src/HotelManagement.Api/LanAccess.cs) | Проверка частного IP, сертификат и порт 8443 для гостя |
| [HotelAccess.cs](../src/HotelManagement.Api/HotelAccess.cs) | Проверки доступа, `MapGuestArea`, гостевые операции, `OwnsBooking` |
| [HotelEndpoints.cs](../src/HotelManagement.Api/HotelEndpoints.cs) | Проверка доступности, список броней, гости, смена статуса, история, услуги и HTTP-коды |
| [Management.cs](../src/HotelManagement.Api/Management.cs) | `SaveRoom`, `SaveCategory`, `ArchiveRoom`, `RestoreRoom`, `RenameGuest`, состояние номерного фонда |
| [HotelStore.cs](../src/HotelManagement.Api/HotelStore.cs) | `Initialize`, `Begin`, `LockRate`, `TryAddReservation`, `Add`, `Find`, `History`, SQL и преобразование строк |
| [HotelStore.Operations.cs](../src/HotelManagement.Api/HotelStore.Operations.cs) | `IsAvailable`, `SetRoomBlocked`, `ChangeStatus`, `AddService`, `ModifyService`, списки гостей и услуг |
| [Database/schema.sql](../src/HotelManagement.Api/Database/schema.sql) и [SeedData.cs](../src/HotelManagement.Api/SeedData.cs) | Структура БД, обновление существующих таблиц и начальный номерной фонд |

`HotelStore` объявлен как `partial`. Части в четырёх файлах относятся к одному классу. Например, `SaveRoom` объявлен в Management.cs, а метод блокировки строки `LockRoom` — в HotelStore.cs.

## Браузер и тесты

В [wwwroot](../src/HotelManagement.Api/wwwroot) файлы `index.html` и `guest.js` обслуживают гостя. Файлы `admin/index.html` и `hotel.js` обслуживают администратора. Общий модуль `charges.js` форматирует суммы, управляет позициями услуг и подготавливает время заказа. Стили находятся в `hotel.css`. Сервер вычисляет итоговую стоимость.

В [tests](../tests) находятся модульные тесты, интеграционные сценарии и `journal.test.cjs` для Edge. Хранилища `InMemoryBookingStore` и `InMemoryRoomStore` позволяют проверить логику без подключения к рабочей базе. [Как запустить тесты](testing.md).

## Учётные записи гостей

`HotelAccess.cs` проверяет данные формы, хеширует пароль и управляет сеансом. `GuestAccounts.cs` содержит часть класса HotelStore с SQL для аккаунтов и сеансов. `GuestService.Register` по-прежнему создаёт карточку гостя. Для регистрации через сайт карточка и аккаунт записываются в одной транзакции.
