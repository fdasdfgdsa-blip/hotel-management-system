# Зависимости v1.1.1

Для сборки нужен .NET SDK 9, для работы — ASP.NET Core 9 и PostgreSQL (проверена версия 18). В Docker SDK используется только на этапе публикации. Веб-клиент использует стандартные модули браузера, Fetch и DOM.

Api ссылается на Booking, Guests, Rooms и Services. Общие DTO и интерфейсы находятся в Contracts. Booking вызывает каталог и резервирование через IRoomCatalogService и IRoomReservationService. Реализация HotelStore входит в Api и использует Npgsql 9.0.4. Схема SQL встроена в сборку. InMemory-хранилища нужны для проверок без PostgreSQL. Интеграционные тесты используют xUnit, WebApplicationFactory и отдельные схемы БД.

Для дополнительных [браузерных тестов](testing.md) используются Node.js 24, Playwright и Edge. Запуск приложения и dotnet test от них не зависят.
