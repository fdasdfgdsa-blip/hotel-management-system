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
