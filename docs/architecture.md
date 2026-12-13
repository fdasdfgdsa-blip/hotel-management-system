# Архитектурная схема

Проект состоит из браузерного клиента, HTTP API и четырёх серверных модулей. Контракты и модели обмена вынесены в `HotelManagement.Contracts`. Реализация хранилища PostgreSQL находится в API, где регистрируются зависимости и задаётся граница транзакции бронирования.

```mermaid
flowchart TD
    Client["Браузер · HTML / CSS / JavaScript"] -->|HTTP / JSON| API["ApiHost"]
    API --> Booking["BookingModule"]
    API --> Rooms["RoomModule"]
    API --> Guests["GuestModule"]
    API --> Services["ServiceModule"]
    Booking -->|IRoomCatalogService и IRoomReservationService| Rooms
    Booking -->|IBookingStore| Store["HotelStore"]
    Rooms -->|IRoomStore| Store
    Guests -->|IGuestStore| Store
    Services -->|IBookingServiceStore| Store
    Store --> PostgreSQL[("PostgreSQL")]
```

Схема связей таблиц и описание транзакций доступны в [документации базы данных](database.md).

## Состояние схемы в v1.1.0

Текущая схема приведена выше. Изображение img/architecture.png относится к проектированию первого этапа и показывает ранний вариант SQLite / EF Core. В рабочем приложении HotelStore выполняет параметризованные команды Npgsql в PostgreSQL. В одном запросе интерфейсы хранилищ разрешаются в один scoped-экземпляр. Management.cs обслуживает каталог и редактирование гостей, HotelAccess.cs проверяет права, HotelEndpoints.cs и Program.cs регистрируют остальные маршруты. Браузер загружает общий модуль charges.js для обоих кабинетов.
